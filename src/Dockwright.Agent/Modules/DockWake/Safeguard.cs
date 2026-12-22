using System.Diagnostics;
using Microsoft.Win32;
using Dockwright.Core;
using Dockwright.Core.DockWake;
using Dockwright.Core.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;

namespace Dockwright.Agent.Modules.DockWake;

/// <summary>Backup files plus one RunOnce entry that undoes the changes after a power loss.</summary>
static class Backups
{
    const string RunOnceKey = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
    static readonly string RunOnceValue = "DockwrightRecover" + InstanceName.Suffix;
    static readonly string LidPath = Path.Combine(Log.Folder, "lid-backup.json"), TimeoutPath = Path.Combine(Log.Folder, "timeout-backup.json");

    public static LidBackupFile Lid { get; } = new(LidPath);
    public static TimeoutBackupFile Timeouts { get; } = new(TimeoutPath);

    public static void Changed()
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunOnceKey);
        if (File.Exists(LidPath) || File.Exists(TimeoutPath)) key.SetValue(RunOnceValue, $"\"{Environment.ProcessPath}\" --recover");
        else key.DeleteValue(RunOnceValue, throwOnMissingValue: false);
    }
}

sealed class GuardedLidStore : ILidBackupStore
{
    public LidBackup? Load() => Backups.Lid.Load();
    public void Save(LidBackup backup) { Backups.Lid.Save(backup); Backups.Changed(); }
    public void Clear() { Backups.Lid.Clear(); Backups.Changed(); }
}

sealed class GuardedTimeoutStore : ITimeoutBackupStore
{
    public TimeoutBackup? Load() => Backups.Timeouts.Load();
    public void Save(TimeoutBackup backup) { Backups.Timeouts.Save(backup); Backups.Changed(); }
    public void Clear() { Backups.Timeouts.Clear(); Backups.Changed(); }
}

/// <summary>Keeps the backups in memory for dry runs.</summary>
sealed class MemoryStore : ILidBackupStore, ITimeoutBackupStore
{
    LidBackup? _lid;
    TimeoutBackup? _timeouts;
    LidBackup? ILidBackupStore.Load() => _lid;
    TimeoutBackup? ITimeoutBackupStore.Load() => _timeouts;
    public void Save(LidBackup backup) => _lid = backup;
    public void Save(TimeoutBackup backup) => _timeouts = backup;
    void ILidBackupStore.Clear() => _lid = null;
    void ITimeoutBackupStore.Clear() => _timeouts = null;
}

/// <summary>
/// Second process that sleeps until the agent ends. After a crash it restores the power settings and,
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
        // First, so a problem with the lid cannot leave the timeouts changed.
        try { if (new TimeoutOverrideManager(new WindowsTimeoutPolicy(), new GuardedTimeoutStore()).Recover()) Log.Write("agent ended unexpectedly, timeouts restored"); }
        catch (Exception e) { Log.Write($"restoring the timeouts failed: {e.Message}"); }
        var store = new GuardedLidStore();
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
