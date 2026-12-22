using Dockwright.Core.DockWake;

namespace Dockwright.Core.Tests;

public class MachineTests
{
    static readonly DockWakeOptions Defaults = new();
    readonly DockWakeMachine _m = new();

    List<DockWakeEffect> Start(bool docked = false, bool lidClosed = false, bool onBattery = true, int? battery = 80, DockWakeOptions? options = null)
        => [.. _m.Handle(new Started(options ?? Defaults, docked, lidClosed, onBattery, battery))];
    List<DockWakeEffect> Do(DockWakeEvent e) => [.. _m.Handle(e)];
    List<DockWakeEffect> Fire(TimerId t) => Do(new TimerElapsed(t));
    void Dock() { Do(new DockObserved(true)); Fire(TimerId.Debounce); }

    // --- start
    [Fact]
    public void Start_docked_keeps_awake_without_restarting_explorer()
    {
        var e = Start(docked: true);
        Assert.Contains(new KeepAwake(true), e);
        Assert.Contains(new SetLidOverride(LidScope.AcAndDc), e);
        Assert.DoesNotContain(e, x => x is RestartExplorer);
    }

    [Fact]
    public void Start_undocked_overrides_only_the_battery_lid_action()
        => Assert.Equal([new SetLidOverride(LidScope.Dc)], Start());

    [Fact]
    public void Start_with_closed_lid_on_battery_goes_back_to_sleep_after_short_delay()
        => Assert.Contains(new StartTimer(TimerId.Lid, TimeSpan.FromSeconds(10)), Start(lidClosed: true));

    [Fact]
    public void Start_with_closed_lid_on_mains_is_left_to_windows()
        => Assert.DoesNotContain(Start(lidClosed: true, onBattery: false), x => x is StartTimer);

    // --- debounce
    [Fact]
    public void Dock_acts_only_after_debounce_and_in_order()
    {
        Start();
        Assert.Equal([new StartTimer(TimerId.Debounce, TimeSpan.FromSeconds(2))], Do(new DockObserved(true)));
        Assert.Empty(Do(new DockObserved(true)));
        Assert.Equal([new RestartExplorer(), new KeepAwake(true), new SetLidOverride(LidScope.AcAndDc)], Fire(TimerId.Debounce));
        Assert.Empty(Fire(TimerId.Debounce));
    }

    [Fact]
    public void Flicker_does_nothing()
    {
        Start();
        Do(new DockObserved(true));
        Assert.Equal([new CancelTimer(TimerId.Debounce)], Do(new DockObserved(false)));
        Assert.Empty(Fire(TimerId.Debounce));
    }

    [Fact]
    public void Undock_releases_before_restarting_explorer()
    {
        Start(docked: true);
        Do(new DockObserved(false));
        Assert.Equal([new KeepAwake(false), new RestartExplorer(), new SetLidOverride(LidScope.Dc)], Fire(TimerId.Debounce));
    }

    [Fact]
    public void Explorer_restart_is_switchable_per_direction()
    {
        Start(options: Defaults with { RestartOnDock = false });
        Do(new DockObserved(true));
        Assert.DoesNotContain(new RestartExplorer(), Fire(TimerId.Debounce));
        Do(new DockObserved(false));
        Assert.Contains(new RestartExplorer(), Fire(TimerId.Debounce));
    }

    // --- suspend and resume
    [Fact]
    public void Devices_vanishing_briefly_around_resume_cause_no_action()
    {
        Start(docked: true);
        Do(new Suspending());
        Assert.Empty(Do(new DockObserved(false)));
        Assert.Equal([new StartTimer(TimerId.ResumeSettle, TimeSpan.FromSeconds(3))], Do(new Resumed()));
        Assert.Empty(Do(new DockObserved(true)));
        Assert.Empty(Fire(TimerId.ResumeSettle));
    }

    [Fact]
    public void Undocked_during_sleep_is_noticed_after_resume()
    {
        Start(docked: true);
        Do(new Suspending());
        Do(new Resumed());
        Do(new DockObserved(false));
        Assert.Equal([new StartTimer(TimerId.Debounce, TimeSpan.FromSeconds(2))], Fire(TimerId.ResumeSettle));
        Assert.Contains(new KeepAwake(false), Fire(TimerId.Debounce));
    }

    [Fact]
    public void Resume_in_a_bag_goes_back_to_sleep()
    {
        Start();
        Do(new LidChanged(true));
        Fire(TimerId.Lid);
        Do(new Suspending());
        Do(new Resumed());
        Assert.Equal([new KeepAwake(true), new StartTimer(TimerId.Lid, TimeSpan.FromSeconds(10))], Fire(TimerId.ResumeSettle));
        Assert.Contains(new PerformOriginalLidAction(true), Fire(TimerId.Lid));
    }

    [Fact]
    public void Suspend_during_debounce_does_not_lose_the_change()
    {
        Start();
        Do(new DockObserved(true));
        Assert.Contains(new CancelTimer(TimerId.Debounce), Do(new Suspending()));
        Do(new Resumed());
        Fire(TimerId.ResumeSettle);
        Assert.Contains(new KeepAwake(true), Fire(TimerId.Debounce));
    }

    // --- lid table
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Lid_closed_at_dock_stays_on(bool onBattery)
    {
        Start(docked: true, onBattery: onBattery);
        Assert.Empty(Do(new LidChanged(true)));
    }

    [Fact]
    public void Lid_closed_on_battery_locks_and_starts_grace_then_acts()
    {
        Start();
        Assert.Equal([new LockSession(), new KeepAwake(true), new StartTimer(TimerId.Lid, TimeSpan.FromMinutes(3))], Do(new LidChanged(true)));
        Assert.Equal([new KeepAwake(false), new PerformOriginalLidAction(true)], Fire(TimerId.Lid));
    }

    [Fact]
    public void Lid_closed_on_mains_without_dock_is_left_to_windows()
    {
        Start(onBattery: false);
        Assert.Empty(Do(new LidChanged(true)));
    }

    [Fact]
    public void Undock_with_closed_lid_acts_after_ten_seconds_with_current_power_source()
    {
        Start(docked: true, lidClosed: true, onBattery: false);
        Do(new DockObserved(false));
        var e = Fire(TimerId.Debounce);
        Assert.Contains(new StartTimer(TimerId.Lid, TimeSpan.FromSeconds(10)), e);
        Assert.DoesNotContain(e, x => x is SetLidOverride);
        Assert.Equal([new KeepAwake(false), new PerformOriginalLidAction(false), new SetLidOverride(LidScope.Dc)], Fire(TimerId.Lid));
    }

    [Fact]
    public void Opening_the_lid_cancels_grace()
    {
        Start();
        Do(new LidChanged(true));
        Assert.Equal([new CancelTimer(TimerId.Lid), new KeepAwake(false)], Do(new LidChanged(false)));
        Assert.Empty(Fire(TimerId.Lid));
    }

    [Fact]
    public void Docking_cancels_grace_at_once_even_before_debounce()
    {
        Start();
        Do(new LidChanged(true));
        Assert.Contains(new CancelTimer(TimerId.Lid), Do(new DockObserved(true)));
        var e = Fire(TimerId.Debounce);
        Assert.DoesNotContain(new KeepAwake(false), e);
        Assert.Contains(new SetLidOverride(LidScope.AcAndDc), e);
        Assert.DoesNotContain(e, x => x is PerformOriginalLidAction);
    }

    [Fact]
    public void Dock_flicker_during_grace_still_ends_in_sleep()
    {
        Start();
        Do(new LidChanged(true));
        Do(new DockObserved(true));
        Assert.Contains(new StartTimer(TimerId.Lid, TimeSpan.FromSeconds(10)), Do(new DockObserved(false)));
    }

    [Fact]
    public void Charger_during_grace_keeps_grace_and_uses_mains_action()
    {
        Start();
        Do(new LidChanged(true));
        Assert.Empty(Do(new PowerChanged(false, 80)));
        Assert.Equal([new KeepAwake(false), new PerformOriginalLidAction(false)], Fire(TimerId.Lid));
    }

    [Fact]
    public void Low_battery_skips_grace()
    {
        Start(battery: 14);
        Assert.Equal([new LockSession(), new PerformOriginalLidAction(true)], Do(new LidChanged(true)));
    }

    [Fact]
    public void Fifteen_percent_still_gets_grace()
    {
        Start(battery: 15);
        Assert.Contains(Do(new LidChanged(true)), x => x is StartTimer);
    }

    [Fact]
    public void Battery_dropping_low_during_grace_ends_it()
    {
        Start(battery: 15);
        Do(new LidChanged(true));
        Assert.Equal([new CancelTimer(TimerId.Lid), new KeepAwake(false), new PerformOriginalLidAction(true)], Do(new PowerChanged(true, 14)));
    }

    [Fact]
    public void Disabled_grace_and_dock_lid_option_leave_windows_alone()
    {
        var e = Start(options: Defaults with { GraceEnabled = false, StayAwakeLidClosed = false });
        Assert.Empty(e);
        Assert.Empty(Do(new LidChanged(true)));
        Do(new LidChanged(false));
        Do(new DockObserved(true));
        Assert.DoesNotContain(Fire(TimerId.Debounce), x => x is SetLidOverride);
    }

    [Fact]
    public void Lock_is_optional()
    {
        Start(options: Defaults with { LockOnLidClose = false });
        Assert.DoesNotContain(new LockSession(), Do(new LidChanged(true)));
    }

    // --- deferring Explorer
    [Fact]
    public void Busy_explorer_defers_once_and_restarts_when_done()
    {
        Start();
        Dock();
        Assert.Equal([new Notify(Notice.RestartDeferred), new WatchFileOperations()], Do(new ExplorerBusy()));
        Do(new DockObserved(false));
        Assert.DoesNotContain(new RestartExplorer(), Fire(TimerId.Debounce));
        Assert.Equal([new RestartExplorer()], Do(new FileOperationsFinished()));
        Assert.Empty(Do(new FileOperationsFinished()));
    }

    [Fact]
    public void Undock_with_closed_lid_while_copying_still_sleeps_on_time()
    {
        Start(docked: true, lidClosed: true);
        Do(new ManualRestart());
        Do(new ExplorerBusy());
        Do(new DockObserved(false));
        Fire(TimerId.Debounce);
        Assert.Contains(new PerformOriginalLidAction(true), Fire(TimerId.Lid));
    }

    // --- pause, settings, stop
    [Fact]
    public void Pause_releases_everything_and_resume_adopts_state_silently()
    {
        Start(docked: true);
        Assert.Equal([new KeepAwake(false), new SetLidOverride(LidScope.None), new StartTimer(TimerId.Pause, TimeSpan.FromHours(1))], Do(new Pause(TimeSpan.FromHours(1))));
        Do(new DockObserved(false));
        Assert.Empty(Fire(TimerId.Debounce));
        Do(new DockObserved(true));
        var e = Fire(TimerId.Pause);
        Assert.Contains(new KeepAwake(true), e);
        Assert.DoesNotContain(new RestartExplorer(), e);
    }

    [Fact]
    public void Manual_restart_works_while_paused()
    {
        Start();
        Do(new Pause(null));
        Assert.Equal([new RestartExplorer()], Do(new ManualRestart()));
    }

    [Fact]
    public void Settings_change_applies_live()
    {
        Start(docked: true);
        Assert.Equal([new SetDockRules(0, null, 0), new SetLidOverride(LidScope.None)],
            Do(new OptionsChanged(Defaults with { DockDisplayMinutes = 0, StayAwakeLidClosed = false })));
    }

    [Fact]
    public void Disabling_grace_while_it_runs_acts_now()
    {
        Start();
        Do(new LidChanged(true));
        Assert.Contains(new PerformOriginalLidAction(true), Do(new OptionsChanged(Defaults with { GraceEnabled = false })));
    }

    [Fact]
    public void Stop_restores_and_finishes_a_running_grace()
    {
        Start();
        Do(new LidChanged(true));
        Assert.Equal([new CancelTimer(TimerId.Lid), new KeepAwake(false), new SetLidOverride(LidScope.None), new PerformOriginalLidAction(true)], Do(new Stopping(false)));
    }

    [Fact]
    public void Session_end_restores_but_does_not_sleep()
    {
        Start();
        Do(new LidChanged(true));
        Assert.DoesNotContain(Do(new Stopping(true)), x => x is PerformOriginalLidAction);
    }

    [Fact]
    public void Nothing_happens_after_stop()
    {
        Start();
        Do(new Stopping(false));
        Assert.Empty(Do(new LidChanged(true)));
        Assert.Empty(Do(new DockObserved(true)));
    }

    // --- the list of docks was edited; nothing was plugged or unplugged
    [Fact]
    public void Confirming_the_attached_dock_applies_it_without_explorer_restart()
    {
        Start();
        Assert.Equal([new KeepAwake(true), new SetLidOverride(LidScope.AcAndDc)], Do(new DockListChanged(true)));
        Assert.True(_m.Docked);
    }

    [Fact]
    public void Rejecting_the_attached_dock_releases_it_without_explorer_restart()
    {
        Start(docked: true);
        Assert.Equal([new KeepAwake(false), new SetLidOverride(LidScope.Dc)], Do(new DockListChanged(false)));
    }

    [Fact]
    public void Confirming_a_dock_ends_a_running_grace()
    {
        Start();
        Do(new LidChanged(true));
        Assert.Contains(new CancelTimer(TimerId.Lid), Do(new DockListChanged(true)));
        Assert.Empty(Fire(TimerId.Lid));
    }

    [Fact]
    public void Editing_the_list_drops_a_pending_debounce()
    {
        Start();
        Do(new DockObserved(true));
        Assert.Contains(new CancelTimer(TimerId.Debounce), Do(new DockListChanged(true)));
        Assert.Empty(Fire(TimerId.Debounce));
    }

    [Fact]
    public void Editing_the_list_while_paused_does_nothing_visible()
    {
        Start();
        Do(new Pause(null));
        Assert.Empty(Do(new DockListChanged(true)));
        Assert.Contains(new KeepAwake(true), Do(new Unpause()));
    }

    [Fact]
    public void Nothing_happens_before_the_start()
    {
        DockWakeEvent[] events = [new DockObserved(true), new DockListChanged(true), new LidChanged(true), new PowerChanged(true, 5), new Suspending(), new Resumed(),
            new TimerElapsed(TimerId.Debounce), new ManualRestart(), new Pause(null), new Unpause(), new OptionsChanged(new()), new ExplorerBusy(), new FileOperationsFinished(), new Stopping(false)];
        var machine = new DockWakeMachine();
        Assert.All(events, e => Assert.Empty(machine.Handle(e)));
    }

    // --- display, sleep and lock at the dock
    [Fact]
    public void Sleep_after_a_time_replaces_the_power_request()
        => Assert.Equal([new SetDockRules(null, 30, 0), new SetLidOverride(LidScope.AcAndDc)], Start(docked: true, options: Defaults with { DockSleepMinutes = 30 }));

    [Fact]
    public void Windows_settings_can_stay_in_charge()
        => Assert.Equal([new SetLidOverride(LidScope.AcAndDc)], Start(docked: true, options: Defaults with { DockSleepMinutes = null }));

    [Fact]
    public void Display_that_stays_on_keeps_the_laptop_awake_too()
        => Assert.Equal([new KeepAwake(true), new SetDockRules(0, null, 15), new SetLidOverride(LidScope.AcAndDc)],
            Start(docked: true, options: Defaults with { DockDisplayMinutes = 0, DockSleepMinutes = 30, DockLockMinutes = 15 }));

    [Fact]
    public void Dock_rules_end_when_undocking_pausing_and_stopping()
    {
        var options = Defaults with { DockDisplayMinutes = 0, DockLockMinutes = 5 };
        Start(docked: true, options: options);
        Assert.Contains(SetDockRules.None, Do(new Pause(null)));
        Assert.Contains(new SetDockRules(0, null, 5), Do(new Unpause()));
        Do(new DockObserved(false));
        Assert.Contains(SetDockRules.None, Fire(TimerId.Debounce));
        Do(new DockObserved(true));
        Assert.Contains(new SetDockRules(0, null, 5), Fire(TimerId.Debounce));
        Assert.Contains(SetDockRules.None, Do(new Stopping(false)));
    }

    [Fact]
    public void Dock_rules_do_not_apply_without_a_dock()
        => Assert.DoesNotContain(Start(options: Defaults with { DockDisplayMinutes = 0, DockLockMinutes = 5 }), e => e is SetDockRules);
}
