using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.RestartManager;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.Accessibility;

namespace Dockwright.Agent.Modules.DockWake;

enum RestartResult { Done, Busy, Failed }

/// <summary>Restarts the shell process of this session. <see cref="Run"/> blocks; call it on a worker thread.</summary>
static unsafe class ExplorerRestarter
{
    static readonly TimeSpan TaskbarTimeout = TimeSpan.FromSeconds(5);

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

        if (old != 0)
        {
            var stopped = RestartThroughManager(old);
            // Explorer refuses to close while it copies; killing it then would lose data.
            if (!stopped && FileOperations.Running()) return RestartResult.Busy;
            if (!stopped && ShellProcessId() == old) Kill(old);
        }

        if (!WaitForTaskbar(old))
        {
            Log.Write("taskbar missing, starting explorer directly");
            StartExplorer();
            if (!WaitForTaskbar(old)) { Log.Write("taskbar still missing"); return RestartResult.Failed; }
        }
        Log.Write($"explorer is back as {ShellProcessId()}");
        FolderWindows.Reopen(folders);
        return RestartResult.Done;
    }

    static bool RestartThroughManager(uint pid)
    {
        uint session;
        Span<char> key = stackalloc char[(int)PInvoke.CCH_RM_SESSION_KEY + 1];
        var error = PInvoke.RmStartSession(out session, key);
        if (error != WIN32_ERROR.ERROR_SUCCESS) { Log.Write($"RmStartSession: {error}"); return false; }
        try
        {
            var process = new RM_UNIQUE_PROCESS { dwProcessId = pid };
            var handle = PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (handle.IsNull) return false;
            System.Runtime.InteropServices.ComTypes.FILETIME created, exited, kernel, user;
            PInvoke.GetProcessTimes(handle, &created, &exited, &kernel, &user);
            PInvoke.CloseHandle(handle);
            process.ProcessStartTime = created;
            error = PInvoke.RmRegisterResources(session, 0, null, 1, &process, 0, null);
            if (error == WIN32_ERROR.ERROR_SUCCESS) error = PInvoke.RmShutdown(session, 0, null);
            if (error != WIN32_ERROR.ERROR_SUCCESS) { Log.Write($"restart manager shutdown: {error}"); return false; }
            error = PInvoke.RmRestart(session, 0, null);
            if (error != WIN32_ERROR.ERROR_SUCCESS) Log.Write($"RmRestart: {error}");
            return true;
        }
        finally { PInvoke.RmEndSession(session); }
    }

    static void Kill(uint pid)
    {
        Log.Write("explorer did not close, terminating it");
        var handle = PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_TERMINATE | PROCESS_ACCESS_RIGHTS.PROCESS_SYNCHRONIZE, false, pid);
        if (handle.IsNull) return;
        PInvoke.TerminateProcess(handle, 1);
        PInvoke.WaitForSingleObject(handle, 5000);
        PInvoke.CloseHandle(handle);
    }

    static bool WaitForTaskbar(uint oldPid)
    {
        var end = Environment.TickCount64 + (long)TaskbarTimeout.TotalMilliseconds;
        while (Environment.TickCount64 < end)
        {
            var taskbar = PInvoke.FindWindow("Shell_TrayWnd", null);
            uint pid = 0;
            if (!taskbar.IsNull) PInvoke.GetWindowThreadProcessId(taskbar, &pid);
            if (pid != 0 && pid != oldPid && ShellProcessId() == pid) return true;
            Thread.Sleep(50);
        }
        return false;
    }

    // The agent refuses to run elevated, so this never starts an elevated Explorer.
    static void StartExplorer()
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        fixed (char* p = path) PInvoke.ShellExecute(HWND.Null, null, p, null, null, Windows.Win32.UI.WindowsAndMessaging.SHOW_WINDOW_CMD.SW_SHOWNORMAL);
    }
}

/// <summary>
/// Explorer has no API to ask for running copies. Its progress window is the only sign; it appears
/// about a second after an operation starts.
/// </summary>
static unsafe class FileOperations
{
    const string ProgressWindowClass = "OperationStatusWindow";
    static HWINEVENTHOOK _hook;
    static Action? _finished;

    public static bool Running()
    {
        var found = false;
        PInvoke.EnumWindows(&Visit, (LPARAM)(nint)(&found));
        return found;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static BOOL Visit(HWND window, LPARAM result)
    {
        var name = stackalloc char[64];
        var length = PInvoke.GetClassName(window, name, 64);
        if (!new ReadOnlySpan<char>(name, length).SequenceEqual(ProgressWindowClass)) return true;
        *(bool*)result.Value = true;
        return false;
    }

    /// <summary>Calls back once, on this thread, when no progress window is left. Event based.</summary>
    public static void NotifyWhenFinished(Action finished)
    {
        StopWatching();
        _finished = finished;
        _hook = PInvoke.SetWinEventHook(PInvoke.EVENT_OBJECT_DESTROY, PInvoke.EVENT_OBJECT_DESTROY, HMODULE.Null, &OnEvent, 0, 0, PInvoke.WINEVENT_OUTOFCONTEXT);
        Check();
    }

    public static void StopWatching()
    {
        if (!_hook.IsNull) PInvoke.UnhookWinEvent(_hook);
        (_hook, _finished) = (default, null);
    }

    static void Check()
    {
        if (_finished is not { } finished || Running()) return;
        StopWatching();
        finished();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static void OnEvent(HWINEVENTHOOK hook, uint e, HWND window, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0) return;
        try { Check(); }
        catch (Exception x) { Log.Write($"file operation watch: {x}"); }
    }
}
