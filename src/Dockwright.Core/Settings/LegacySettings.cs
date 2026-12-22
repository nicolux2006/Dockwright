namespace Dockwright.Core.Settings;

/// <summary>Takes over the settings of the time when the program was called Traywright.</summary>
public static class LegacySettings
{
    public const string OldName = "Traywright";

    /// <summary>Copies the settings if there are none yet; the old folder stays as it is.</summary>
    public static bool Import(string oldFolder, string newFolder)
    {
        string source = Path.Combine(oldFolder, "settings.json"), target = Path.Combine(newFolder, "settings.json");
        if (!File.Exists(source) || File.Exists(target)) return false;
        Directory.CreateDirectory(newFolder);
        var temp = target + ".tmp";
        File.Copy(source, temp, overwrite: true);
        File.Move(temp, target);
        return true;
    }
}
