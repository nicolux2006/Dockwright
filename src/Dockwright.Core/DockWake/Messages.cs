namespace Dockwright.Core.DockWake;

public enum TimerId { Debounce, ResumeSettle, Lid, Pause }

/// <summary>Which stored Windows lid values are currently set to "do nothing".</summary>
public enum LidScope { None, Dc, AcAndDc }

public enum Notice { RestartDeferred }

// What happened.
public abstract record DockWakeEvent;
public sealed record Started(DockWakeOptions Options, bool Docked, bool LidClosed, bool OnBattery, int? BatteryPercent) : DockWakeEvent;
/// <summary>Raw, not yet debounced dock presence.</summary>
public sealed record DockObserved(bool Present) : DockWakeEvent;
public sealed record LidChanged(bool Closed) : DockWakeEvent;
public sealed record PowerChanged(bool OnBattery, int? BatteryPercent) : DockWakeEvent;
/// <summary>The user edited the list of docks: take the state over without treating it as docking.</summary>
public sealed record DockListChanged(bool Present) : DockWakeEvent;
public sealed record Suspending : DockWakeEvent;
public sealed record Resumed : DockWakeEvent;
public sealed record TimerElapsed(TimerId Timer) : DockWakeEvent;
public sealed record OptionsChanged(DockWakeOptions Options) : DockWakeEvent;
public sealed record ManualRestart : DockWakeEvent;
/// <summary>Answer to <see cref="RestartExplorer"/>: a copy, move or delete is running.</summary>
public sealed record ExplorerBusy : DockWakeEvent;
public sealed record FileOperationsFinished : DockWakeEvent;
/// <summary>Pauses the automation; without a duration until the program restarts.</summary>
public sealed record Pause(TimeSpan? Duration) : DockWakeEvent;
public sealed record Unpause : DockWakeEvent;
public sealed record Stopping(bool SessionEnding) : DockWakeEvent;

// What to do about it.
public abstract record DockWakeEffect;
public sealed record StartTimer(TimerId Timer, TimeSpan Delay) : DockWakeEffect;
public sealed record CancelTimer(TimerId Timer) : DockWakeEffect;
public sealed record RestartExplorer : DockWakeEffect;
public sealed record WatchFileOperations : DockWakeEffect;
public sealed record KeepAwake(bool System) : DockWakeEffect;
/// <summary>
/// Rules while docked. Minutes until display off and sleep: null leaves the Windows setting alone, 0 is
/// never. Minutes without input until locking: 0 is never.
/// </summary>
public sealed record SetDockRules(int? DisplayMinutes, int? SleepMinutes, int LockMinutes) : DockWakeEffect
{
    public static readonly SetDockRules None = new(null, null, 0);
}
public sealed record SetLidOverride(LidScope Scope) : DockWakeEffect;
public sealed record PerformOriginalLidAction(bool OnBattery) : DockWakeEffect;
public sealed record LockSession : DockWakeEffect;
public sealed record Notify(Notice Notice) : DockWakeEffect;
