namespace Traywright.Core.DockWake;

public sealed record DockWakeOptions
{
    public const int LowBatteryPercent = 15;

    public bool RestartOnDock { get; init; } = true;
    public bool RestartOnUndock { get; init; } = true;
    public bool ReopenFolders { get; init; } = true;
    public bool KeepDisplayOn { get; init; }
    public bool StayAwakeLidClosed { get; init; } = true;
    public bool GraceEnabled { get; init; } = true;
    public int GraceMinutes { get; init; } = 3;
    public int UndockDelaySeconds { get; init; } = 10;
    public bool LockOnLidClose { get; init; } = true;
    public int DebounceSeconds { get; init; } = 2;

    /// <summary>Brings hand-edited values back into their allowed range.</summary>
    public DockWakeOptions Normalize() => this with
    {
        GraceMinutes = Math.Clamp(GraceMinutes, 1, 15),
        UndockDelaySeconds = Math.Clamp(UndockDelaySeconds, 0, 120),
        DebounceSeconds = Math.Clamp(DebounceSeconds, 1, 30),
    };
}
