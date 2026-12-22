using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Dockwright.Core.DockWake;

namespace Dockwright.Core.Settings;

static class AtomicJson
{
    public static void Write<T>(string path, T value, JsonTypeInfo<T> type)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, value, type);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Null if missing or unreadable; unreadable files are kept next to the original.</summary>
    public static T? Read<T>(string path, JsonTypeInfo<T> type) where T : class
    {
        if (!File.Exists(path)) return null;
        try
        {
            if (JsonSerializer.Deserialize(File.ReadAllBytes(path), type) is { } value) return value;
        }
        catch (JsonException) { }
        File.Copy(path, path + ".broken", overwrite: true);
        return null;
    }
}

public sealed class SettingsStore(string path)
{
    public AppSettings Load()
    {
        var firstStart = !File.Exists(path);
        return (AtomicJson.Read(path, CoreJson.Default.AppSettings) ?? new() { SetupDone = !firstStart }).Normalize();
    }

    public void Save(AppSettings settings) => AtomicJson.Write(path, settings, CoreJson.Default.AppSettings);
}

public sealed class LidBackupFile(string path) : ILidBackupStore
{
    public LidBackup? Load() => AtomicJson.Read(path, CoreJson.Default.LidBackup);
    public void Save(LidBackup backup) => AtomicJson.Write(path, backup, CoreJson.Default.LidBackup);
    public void Clear() => File.Delete(path);
}

public sealed class TimeoutBackupFile(string path) : ITimeoutBackupStore
{
    public TimeoutBackup? Load() => AtomicJson.Read(path, CoreJson.Default.TimeoutBackup) is { Changes: not null } b ? b : null;
    public void Save(TimeoutBackup backup) => AtomicJson.Write(path, backup, CoreJson.Default.TimeoutBackup);
    public void Clear() => File.Delete(path);
}
