using System.Text.Json.Serialization;

namespace Dockwright.Core.DockWake;

/// <remarks>"set" instead of "init": the JSON source generator would otherwise reset missing values to false or 0.</remarks>
public sealed record DockWakeOptions
{
    public const int LowBatteryPercent = 15;
    public const int MaxMinutes = 24 * 60;

    public bool RestartOnDock { get; set; } = true;
    public bool RestartOnUndock { get; set; } = true;
    public bool ReopenFolders { get; set; } = true;
    /// <summary>Minutes without use until the display turns off at the dock; null: as set in Windows, 0: never.</summary>
    public int? DockDisplayMinutes { get; set; }
    /// <summary>Minutes without use until the laptop may sleep at the dock; null: as set in Windows, 0: never.</summary>
    public int? DockSleepMinutes { get; set; } = 0;
    /// <summary>Minutes without use until the session is locked at the dock; 0: never.</summary>
    public int DockLockMinutes { get; set; }
    public bool StayAwakeLidClosed { get; set; } = true;
    public bool GraceEnabled { get; set; } = true;
    public int GraceMinutes { get; set; } = 3;
    public int UndockDelaySeconds { get; set; } = 10;
    public bool LockOnLidClose { get; set; } = true;
    public int DebounceSeconds { get; set; } = 2;

    /// <summary>A display that never turns off keeps the machine awake as well.</summary>
    [JsonIgnore]
    public bool NeverSleepsAtDock => DockSleepMinutes == 0 || DockDisplayMinutes == 0;

    /// <summary>Brings hand-edited values back into their allowed range.</summary>
    public DockWakeOptions Normalize() => this with
    {
        GraceMinutes = Math.Clamp(GraceMinutes, 1, 15),
        UndockDelaySeconds = Math.Clamp(UndockDelaySeconds, 0, 120),
        DebounceSeconds = Math.Clamp(DebounceSeconds, 1, 30),
        DockDisplayMinutes = ClampMinutes(DockDisplayMinutes),
        DockSleepMinutes = ClampMinutes(DockSleepMinutes),
        DockLockMinutes = ClampMinutes(DockLockMinutes) ?? 0,
    };

    static int? ClampMinutes(int? minutes) => minutes is { } m ? Math.Clamp(m, 0, MaxMinutes) : null;
}
