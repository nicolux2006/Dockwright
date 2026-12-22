using System.Diagnostics;
using Microsoft.Win32;
using Dockwright.Core.DockWake;
using Dockwright.Core.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;

namespace Dockwright.Agent.Modules.DockWake;

/// <summary>Backup file plus a RunOnce entry that undoes the change after a power loss.</summary>
sealed class GuardedBackupStore : ILidBackupStore
{
    const string RunOnceKey = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
    const string RunOnceValue = "DockwrightRecover";
    readonly LidBackupFile _file = new(Path.Combine(Log.Folder, "lid-backup.json"));

    public LidBackup? Load() => _file.Load();

    public void Save(LidBackup backup)
    {
        _file.Save(backup);
        using var key = Registry.CurrentUser.CreateSubKey(RunOnceKey);
        key.SetValue(RunOnceValue, $"\"{Environment.ProcessPath}\" --recover");
    }

    public void Clear()
    {
        _file.Clear();
        using var key = Registry.CurrentUser.OpenSubKey(RunOnceKey, writable: true);
        key?.DeleteValue(RunOnceValue, throwOnMissingValue: false);
    }
}

/// <summary>Keeps the backup in memory for dry runs.</summary>
sealed class MemoryBackupStore : ILidBackupStore
{
    LidBackup? _backup;
    public LidBackup? Load() => _backup;
    public void Save(LidBackup backup) => _backup = backup;
    public void Clear() => _backup = null;
}

/// <summary>
/// Second process that sleeps until the agent ends. After a crash it restores the lid values and,
/// with the lid closed and no dock, performs the original action.
/// </summary>
static unsafe class Watchdog
{
    /// <summary>Entry point of the watchdog process.</summary>
    public static int Run(uint agentPid)
    {
        var agent = PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_SYNCHRONIZE, false, agentPid);
        if (!agent.IsNull)
        {
            PInvoke.WaitForSingleObject(agent, uint.MaxValue);
            PInvoke.CloseHandle(agent);
        }
        return Recover(performLidAction: true);
    }

    /// <summary>Does nothing after a clean exit, because the agent removes its backup.</summary>
    public static int Recover(bool performLidAction)
    {
        var store = new GuardedBackupStore();
        var backup = store.Load();
        var manager = new LidOverrideManager(new WindowsLidPolicy(), store);
        if (!manager.Recover()) return 0;
        Log.Write("agent ended unexpectedly, lid values restored");
        if (!performLidAction || !LidState.IsClosed()) return 0;
        if (backup?.Overridden(PowerEvents.Read().OnBattery) is not { } action) return 0;
        var docks = new SettingsStore(Path.Combine(Log.Folder, "settings.json")).Load().DockWake.Docks;
        if (DockMatcher.Find(docks, DeviceQuery.PresentDockDevices()) is null) PowerActions.Perform(action);
        return 0;
    }

    /// <summary>Starts the watchdog for this process and calls back if it dies.</summary>
    public static Process? Start(Action died)
    {
        var process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["--watchdog", Environment.ProcessId.ToString()]) { UseShellExecute = false });
        if (process is null) return null;
        process.EnableRaisingEvents = true;
        process.Exited += (_, _) => died();
        return process;
    }
}
