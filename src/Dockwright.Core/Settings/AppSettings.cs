using System.Text.Json.Serialization;
using Dockwright.Core.DockWake;

namespace Dockwright.Core.Settings;

public sealed class AppSettings
{
    /// <summary>"de", "en" or null for the Windows language.</summary>
    public string? Language { get; set; }
    /// <summary>"light", "dark" or null for the Windows setting.</summary>
    public string? Theme { get; set; }
    public bool Notifications { get; set; } = true;
    public bool AutoUpdate { get; set; } = true;
    /// <summary>
    /// False only on a first start (see <see cref="SettingsStore.Load"/>); files of older versions
    /// do not contain it, so their users are not asked again.
    /// </summary>
    public bool SetupDone { get; set; } = true;
    public DockWakeSettings DockWake { get; set; } = new();

    public AppSettings Normalize()
    {
        DockWake ??= new();
        DockWake.Options = (DockWake.Options ?? new()).Normalize();
        DockWake.Docks ??= [];
        DockWake.Docks.RemoveAll(d => d?.Devices is null);
        return this;
    }
}

public sealed class DockWakeSettings
{
    public int Version { get; set; } = 1;
    public bool Enabled { get; set; } = true;
    public bool DetectDocks { get; set; } = true;
    public DockWakeOptions Options { get; set; } = new();
    public List<DockProfile> Docks { get; set; } = [];
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(LidBackup))]
[JsonSerializable(typeof(TimeoutBackup))]
public sealed partial class CoreJson : JsonSerializerContext;
