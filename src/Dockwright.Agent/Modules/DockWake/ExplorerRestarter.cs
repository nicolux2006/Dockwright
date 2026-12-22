using Dockwright.Core.DockWake;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.RestartManager;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Dockwright.Agent.Modules.DockWake;

enum RestartResult { Done, Busy, Failed }

/// <summary>Restarts the shell process of this session. <see cref="Run"/> blocks; call it on a worker thread.</summary>
static unsafe class ExplorerRestarter
{
    public static uint ShellProcessId()
    {
        uint pid = 0;
        var shell = PInvoke.GetShellWindow();
        if (!shell.IsNull) PInvoke.GetWindowThreadProcessId(shell, &pid);
        return pid;
    }

    public static RestartResult Run(bool reopenFolders, bool dryRun)
    {
        if (FileOperations.Running()) return RestartResult.Busy;
        var old = ShellProcessId();
        var folders = reopenFolders && old != 0 ? FolderWindows.Capture() : [];
        Log.Write($"restarting explorer {old}, {folders.Count} folder windows");
        if (dryRun)
        {
            foreach (var folder in folders) Log.Write($"dry run: would reopen {folder}");
            return RestartResult.Done;
        }

        var result = Supervise(old);
        Log.Write($"explorer restart: {result}, shell is now {ShellProcessId()}");
        if (result == RestartResult.Done) FolderWindows.Reopen(folders);
        return result;
    }

    /// <summary>Asks Explorer to close and follows <see cref="ShellRestartPolicy"/> until a new shell is steady.</summary>
    static RestartResult Supervise(uint old)
    {
        // Holding the handle keeps the process id from being reused.
        var process = old == 0 ? HANDLE.Null : PInvoke.OpenProcess(
            PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_ACCESS_RIGHTS.PROCESS_TERMINATE | PROCESS_ACCESS_RIGHTS.PROCESS_SYNCHRONIZE, false, old);
        using var manager = process.IsNull ? null : new RestartManager(old, process);
        var policy = new ShellRestartPolicy();
        var start = Environment.TickCount64;
        try
        {
            while (true)
            {
                var taskbar = TaskbarOwner(out var responds);
                var snapshot = new ShellSnapshot(
                    OldAlive: !process.IsNull && PInvoke.WaitForSingleObject(process, 0) == WAIT_EVENT.WAIT_TIMEOUT,
                    OldHasTaskbar: old != 0 && taskbar == old,
                    NewShellResponds: taskbar != 0 && taskbar != old && responds,
                    Copying: FileOperations.Running());
                var elapsed = TimeSpan.FromMilliseconds(Environment.TickCount64 - start);
                var step = policy.Next(elapsed, snapshot);
                if (step != ShellStep.Wait) Log.Write($"  {elapsed.TotalSeconds:0.0} s: {step} ({snapshot})");
                switch (step)
                {
                    case ShellStep.Busy: return RestartResult.Busy;
                    case ShellStep.Done: return RestartResult.Done;
                    case ShellStep.Failed: return RestartResult.Failed;
                    case ShellStep.EndOld: PInvoke.TerminateProcess(process, 1); break;
                    case ShellStep.StartShell when manager?.TryRestart() == true: break;
                    case ShellStep.StartShell: StartExplorer(); break;
                }
                Thread.Sleep(50);
            }
        }
        finally { if (!process.IsNull) PInvoke.CloseHandle(process); }
    }

    static uint TaskbarOwner(out bool responds)
    {
        responds = false;
        var taskbar = PInvoke.FindWindow("Shell_TrayWnd", null);
        if (taskbar.IsNull) return 0;
        uint pid = 0;
        PInvoke.GetWindowThreadProcessId(taskbar, &pid);
        nuint ignored;
        responds = PInvoke.SendMessageTimeout(taskbar, PInvoke.WM_NULL, 0, 0, SEND_MESSAGE_TIMEOUT_FLAGS.SMTO_ABORTIFHUNG, 200, &ignored) != 0;
        return pid;
    }

    // The agent refuses to run elevated, so this never starts an elevated Explorer.
    static void StartExplorer()
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        fixed (char* p = path) PInvoke.ShellExecute(HWND.Null, null, p, null, null, SHOW_WINDOW_CMD.SW_SHOWNORMAL);
    }
}

/// <summary>
/// Closes one process through the Restart Manager. RmShutdown can block for 30 seconds, so it runs
/// on its own thread and the caller watches the process itself.
/// </summary>
sealed unsafe class RestartManager : IDisposable
{
    readonly uint _session;
    readonly Thread? _shutdown;
    Thread? _restart;
    volatile bool _closed;

    public RestartManager(uint pid, HANDLE process)
    {
        Span<char> key = stackalloc char[(int)PInvoke.CCH_RM_SESSION_KEY + 1];
        var error = PInvoke.RmStartSession(out _session, key);
        if (error != WIN32_ERROR.ERROR_SUCCESS) { Log.Write($"RmStartSession: {error}"); return; }
        System.Runtime.InteropServices.ComTypes.FILETIME created, exited, kernel, user;
        PInvoke.GetProcessTimes(process, &created, &exited, &kernel, &user);
        var target = new RM_UNIQUE_PROCESS { dwProcessId = pid, ProcessStartTime = created };
        error = PInvoke.RmRegisterResources(_session, 0, null, 1, &target, 0, null);
        if (error != WIN32_ERROR.ERROR_SUCCESS) { Log.Write($"RmRegisterResources: {error}"); return; }
        _shutdown = new Thread(() =>
        {
            var result = PInvoke.RmShutdown(_session, 0, null);
            _closed = result == WIN32_ERROR.ERROR_SUCCESS;
            Log.Write($"  RmShutdown: {result}");
        }) { IsBackground = true };
        _shutdown.Start();
    }

    /// <summary>Lets the Restart Manager start what it closed. False if it did not close it; works only once.</summary>
    public bool TryRestart()
    {
        if (_shutdown is null || _restart is not null || !_shutdown.Join(500) || !_closed) return false;
        _restart = new Thread(() => Log.Write($"  RmRestart: {PInvoke.RmRestart(_session, 0, null)}")) { IsBackground = true };
        _restart.Start();
        return true;
    }

    public void Dispose()
    {
        if (_shutdown is null) return;
        if (_shutdown.IsAlive || _restart is { IsAlive: true }) PInvoke.RmCancelCurrentTask(_session);
        if (_shutdown.Join(3000) && (_restart?.Join(3000) ?? true)) PInvoke.RmEndSession(_session);
    }
}

