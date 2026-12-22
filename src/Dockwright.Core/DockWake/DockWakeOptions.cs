namespace Dockwright.Core.DockWake;

/// <remarks>"set" instead of "init": the JSON source generator would otherwise reset missing values to false or 0.</remarks>
public sealed record DockWakeOptions
{
    public const int LowBatteryPercent = 15;

    public bool RestartOnDock { get; set; } = true;
    public bool RestartOnUndock { get; set; } = true;
    public bool ReopenFolders { get; set; } = true;
    public bool StayAwake { get; set; } = true;
    public bool KeepDisplayOn { get; set; }
    public bool StayAwakeLidClosed { get; set; } = true;
    public bool GraceEnabled { get; set; } = true;
    public int GraceMinutes { get; set; } = 3;
    public int UndockDelaySeconds { get; set; } = 10;
    public bool LockOnLidClose { get; set; } = true;
    public int DebounceSeconds { get; set; } = 2;

    /// <summary>Brings hand-edited values back into their allowed range.</summary>
    public DockWakeOptions Normalize() => this with
    {
        GraceMinutes = Math.Clamp(GraceMinutes, 1, 15),
        UndockDelaySeconds = Math.Clamp(UndockDelaySeconds, 0, 120),
        DebounceSeconds = Math.Clamp(DebounceSeconds, 1, 30),
    };
}
