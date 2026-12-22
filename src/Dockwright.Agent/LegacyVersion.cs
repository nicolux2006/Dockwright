using Dockwright.Agent.Modules.DockWake;
using Dockwright.Core.DockWake;
using Dockwright.Core.Settings;
using Microsoft.Win32;

namespace Dockwright.Agent;

/// <summary>Replaces an earlier version that still used the old program name.</summary>
static class LegacyVersion
{
    static string Folder => Path.Combine(Path.GetDirectoryName(Log.Folder)!, LegacySettings.OldName);

    /// <summary>Both versions together would fight over the lid values.</summary>
    public static bool IsRunning()
    {
        if (!Mutex.TryOpenExisting($@"Local\{LegacySettings.OldName}", out var mutex)) return false;
        mutex.Dispose();
        return true;
    }

    /// <summary>Call only while the old version is not running.</summary>
    public static void TakeOver(bool dryRun)
    {
        try
        {
            if (LegacySettings.Import(Folder, Log.Folder)) Log.Write($"settings copied from {Folder}");
            if (dryRun) return;
            // Values a crash left behind have to be restored before their RunOnce entry goes.
            if (new LidOverrideManager(new WindowsLidPolicy(), new LidBackupFile(Path.Combine(Folder, "lid-backup.json"))).Recover())
                Log.Write("lid values of the old version restored");
            Remove("Run", LegacySettings.OldName);
            Remove("RunOnce", LegacySettings.OldName + "Recover");
        }
        catch (Exception e) { Log.Write($"taking over the old version failed: {e.Message}"); }
    }

    static void Remove(string key, string value)
    {
        using var run = Registry.CurrentUser.OpenSubKey($@"Software\Microsoft\Windows\CurrentVersion\{key}", writable: true);
        run?.DeleteValue(value, throwOnMissingValue: false);
    }
}
