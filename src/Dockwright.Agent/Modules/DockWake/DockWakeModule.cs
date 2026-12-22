using System.Diagnostics;
using Dockwright.Agent.Shell;
using Dockwright.Core;
using Dockwright.Core.DockWake;
using Dockwright.Core.Settings;
using Windows.Win32;
using Windows.Win32.System.Power;

namespace Dockwright.Agent.Modules.DockWake;

/// <summary>What a module may use of the agent.</summary>
interface IAgentServices
{
    AppSettings Settings { get; }
    bool DryRun { get; }
    void SaveSettings();
    void Exit();
    void Notify(string title, string text);
    /// <summary>Adds a line to "recent actions" in the settings window.</summary>
    void Recent(string text);
    /// <summary>Tray icon, tooltip, menu or settings window may look different now.</summary>
    void StatusChanged();
}

/// <summary>
/// Feeds Windows events into <see cref="DockWakeMachine"/> and executes its effects. Until the
/// setup is finished the machine is never started, so only the dock detection runs.
/// </summary>
sealed unsafe class DockWakeModule(IAgentServices agent) : IModule
{
    DockWakeMachine _machine = new();
    MessageWindow? _window;
    PowerEvents? _powerEvents;
    PowerKeeper? _power;
    DockTracker? _tracker;
    LidOverrideManager? _lid;
    TimeoutOverrideManager? _timeouts;
    IdleLocker? _idle;
    Process? _watchdog;
    DockProfile? _dock;
    bool _restarting, _restartAgain, _started;

    DockWakeSettings Settings => agent.Settings.DockWake;

    public string Id => "dockwake";
    public string Name => "DockWake";
    public bool Active => _machine.Docked && !_machine.Paused;
    public bool Docked => _machine.Docked;
    public bool Paused => _machine.Paused;
    public bool PolicyManaged { get; private set; }
    public bool TimeoutsManaged { get; private set; }
    public DockTracker? Tracker => _tracker;
    public string Status => !agent.Settings.SetupDone ? Strings.SetupPending
        : _machine.Paused ? Strings.PausedStatus
        : _machine.Docked ? Strings.Docked(_dock?.Name, Settings.Options.NeverSleepsAtDock)
        : Settings.Docks.Count == 0 ? Strings.NoDock : Strings.Undocked;

    public IReadOnlyList<ModuleMenuItem> MenuItems => !_started ? [] :
    [
        .. Settings.Docks.Where(d => d.Origin == DockOrigin.Undecided).Take(1).SelectMany(d => (ModuleMenuItem[])
        [
            new(Strings.IsDock(d.Name), () => _tracker?.Decide(d.Id, true)),
            new(Strings.IsNoDock(d.Name), () => _tracker?.Decide(d.Id, false)),
        ]),
        new(Strings.RestartExplorer, RestartNow),
        .. _machine.Paused
            ? (ModuleMenuItem[])[new(Strings.Unpause, Unpause)]
            : [new(Strings.PauseHour, () => Pause(TimeSpan.FromHours(1))), new(Strings.PauseUntilRestart, () => Pause(null))],
    ];

    public void RestartNow() => Feed(new ManualRestart());
    public void Pause(TimeSpan? duration) => Feed(new Pause(duration));
    public void Unpause() => Feed(new Unpause());
    public void OptionsChanged() => Feed(new OptionsChanged(Settings.Options));

    public void Start()
    {
        _machine = new();
        _dock = null;
        _window = new MessageWindow("Dockwright DockWake", OnMessage);
        var setupDone = agent.Settings.SetupDone;
        _tracker = new DockTracker(agent, _window, observeOnly: !setupDone);
        if (!setupDone)
        {
            Log.Write("setup not finished: only watching for docks");
            _tracker.Start();
            return;
        }

        ILidPolicy policy = agent.DryRun ? new DryLidPolicy(new WindowsLidPolicy()) : new WindowsLidPolicy();
        _lid = new LidOverrideManager(policy, agent.DryRun ? new MemoryStore() : new GuardedLidStore());
        if (_lid.Recover()) Log.Write("lid values of an earlier crash restored");
        ITimeoutPolicy timeouts = agent.DryRun ? new DryTimeoutPolicy(new WindowsTimeoutPolicy()) : new WindowsTimeoutPolicy();
        _timeouts = new TimeoutOverrideManager(timeouts, agent.DryRun ? new MemoryStore() : new GuardedTimeoutStore());
        if (_timeouts.Recover()) Log.Write("timeouts of an earlier crash restored");
        TimeoutsManaged = timeouts.IsManaged(PowerTimeout.Display) || timeouts.IsManaged(PowerTimeout.Sleep);
        _idle = new IdleLocker(_window.Handle, LockUnused);
        PolicyManaged = policy.IsManagedByPolicy;
        if (PolicyManaged) { Log.Write("lid action is managed by group policy"); agent.Notify(Name, Strings.PolicyManaged); }
        _power = new PowerKeeper();
        if (!agent.DryRun) StartWatchdog();

        var lidClosed = LidState.IsClosed();
        _tracker.Observed += ObserveDock;
        _tracker.ListChanged += () =>
        {
            if (_tracker?.Current is { } dock) _dock = dock;
            Feed(new DockListChanged(_tracker?.Current is not null));
        };
        // From here on changes are reported; the state read below is the baseline.
        _tracker.Start();
        _powerEvents = new PowerEvents(_window.Handle);
        _dock = _tracker.Current;
        var (onBattery, percent) = PowerEvents.Read();
        _started = true;
        Feed(new Started(Settings.Options, _dock is not null, lidClosed, onBattery, percent));
    }

    public void Stop(bool sessionEnding)
    {
        if (_started) Feed(new Stopping(sessionEnding));
        _started = false;
        FileOperations.StopWatching();
        _tracker?.Dispose();
        _powerEvents?.Dispose();
        _power?.Dispose();
        _window?.Dispose();
        if (_watchdog is { } w)
        {
            // Its job is done: the values are restored.
            _watchdog = null;
            w.EnableRaisingEvents = false;
            if (!w.HasExited) w.Kill();
            w.Dispose();
        }
        (_tracker, _powerEvents, _power, _window, _lid, _timeouts, _idle) = (null, null, null, null, null, null, null);
        _machine = new();
    }

    void StartWatchdog()
    {
        var window = _window!;
        _watchdog = Watchdog.Start(() => window.Post(() =>
        {
            if (!_started) return;
            Log.Write("watchdog ended, starting a new one");
            _watchdog?.Dispose();
            StartWatchdog();
        }));
    }

    // --- events

    nint? OnMessage(uint message, nuint wParam, nint lParam)
    {
        switch (message)
        {
            case PInvoke.WM_TIMER when _tracker?.OnTimer(wParam) == true: return 0;
            case PInvoke.WM_TIMER when wParam == IdleLocker.Timer: _idle?.OnTimer(); return 0;
            case PInvoke.WM_WTSSESSION_CHANGE when wParam is PInvoke.WTS_SESSION_LOCK or PInvoke.WTS_SESSION_UNLOCK:
                _idle?.SessionLocked(wParam == PInvoke.WTS_SESSION_LOCK);
                return 0;
            case PInvoke.WM_TIMER:
                var timer = (TimerId)(int)(wParam - 1);
                PInvoke.KillTimer(_window!.Handle, wParam);
                // Never decide on a stale device list.
                if (timer is TimerId.Debounce or TimerId.ResumeSettle) _tracker!.Refresh();
                Feed(new TimerElapsed(timer));
                return 0;
            case PInvoke.WM_CLOSE: agent.Exit(); return 0;
            case PInvoke.WM_POWERBROADCAST when _started:
                OnPowerBroadcast((uint)wParam, lParam);
                return 1;
        }
        return null;
    }

    void OnPowerBroadcast(uint kind, nint data)
    {
        switch (kind)
        {
            case PInvoke.PBT_APMSUSPEND: Feed(new Suspending()); break;
            case PInvoke.PBT_APMRESUMEAUTOMATIC:
                Feed(new Resumed());
                _tracker!.Refresh();
                break;
            case PInvoke.PBT_POWERSETTINGCHANGE:
                var setting = (POWERBROADCAST_SETTING*)data;
                var id = setting->PowerSetting;
                if (id == PInvoke.GUID_LIDSWITCH_STATE_CHANGE) Feed(new LidChanged(*(uint*)&setting->Data == 0));
                else if (id == PInvoke.GUID_ACDC_POWER_SOURCE || id == PInvoke.GUID_BATTERY_PERCENTAGE_REMAINING)
                {
                    var (onBattery, percent) = PowerEvents.Read();
                    Feed(new PowerChanged(onBattery, percent));
                }
                else
                {
                    RunLogged("lid refresh", () => _lid!.Refresh());
                    RunLogged("timeout refresh", () => _timeouts!.Refresh());
                }
                break;
        }
    }

    void ObserveDock()
    {
        if (_tracker!.Current is { } dock) _dock = dock;
        Feed(new DockObserved(_tracker.Current is not null));
    }

    // --- effects

    void Feed(DockWakeEvent e)
    {
        var effects = _machine.Handle(e);
        if (effects.Count == 0) return;
        Log.Write($"{(e is Started s ? $"Started docked={s.Docked} lidClosed={s.LidClosed} battery={s.OnBattery}" : e)}");
        foreach (var effect in effects)
        {
            Log.Write($"  {effect}");
            RunLogged(effect.GetType().Name, () => Execute(effect));
            if (Describe(effect) is { } text) agent.Recent(text);
        }
        agent.StatusChanged();
    }

    string? Describe(DockWakeEffect effect) => effect switch
    {
        KeepAwake { System: true } => Strings.RecentAwake,
        KeepAwake => Strings.RecentNormal,
        SetDockRules r when r is not { DisplayMinutes: null, SleepMinutes: null } => Strings.RecentRules,
        PerformOriginalLidAction => Strings.RecentLid,
        LockSession => Strings.RecentLocked,
        _ => null,
    };

    void Execute(DockWakeEffect effect)
    {
        switch (effect)
        {
            case StartTimer t: StartTimerCore((nuint)t.Timer + 1, t.Delay); break;
            case CancelTimer t: PInvoke.KillTimer(_window!.Handle, (nuint)t.Timer + 1); break;
            case KeepAwake k: _power!.Set(k.System); break;
            case SetDockRules r:
                _idle!.Set(r.LockMinutes);
                _timeouts!.Apply(r.DisplayMinutes, r.SleepMinutes);
                break;
            case SetLidOverride l: _lid!.Apply(l.Scope); break;
            case PerformOriginalLidAction p:
                var action = _lid!.Original(p.OnBattery);
                if (agent.DryRun) Log.Write($"dry run: lid action {action}");
                else PowerActions.Perform(action);
                break;
            case LockSession when agent.DryRun: break;
            case LockSession: PInvoke.LockWorkStation(); break;
            case Notify { Notice: Notice.RestartDeferred }: agent.Notify(Name, Strings.RestartDeferred); break;
            case WatchFileOperations: FileOperations.NotifyWhenFinished(() => Feed(new FileOperationsFinished())); break;
            case RestartExplorer: RestartExplorerAsync(); break;
        }
    }

    void LockUnused()
    {
        Log.Write($"{(agent.DryRun ? "dry run: " : "")}locking, not used for {Settings.Options.DockLockMinutes} min");
        if (!agent.DryRun) PInvoke.LockWorkStation();
        agent.Recent(Strings.RecentIdleLock);
    }

    void RestartExplorerAsync()
    {
        if (_restarting) { _restartAgain = true; return; }
        _restarting = true;
        var window = _window!;
        var reopen = Settings.Options.ReopenFolders;
        var dryRun = agent.DryRun;
        var thread = new Thread(() =>
        {
            var result = RestartResult.Failed;
            try { result = ExplorerRestarter.Run(reopen, dryRun); }
            catch (Exception e) { Log.Write($"explorer restart: {e}"); }
            window.Post(() =>
            {
                _restarting = false;
                if (result != RestartResult.Busy) agent.Recent(Strings.RecentRestart(result == RestartResult.Failed));
                if (result == RestartResult.Busy) Feed(new ExplorerBusy());
                else if (result == RestartResult.Failed) agent.Notify(Name, Strings.TaskbarMissing);
                else if (_restartAgain) { _restartAgain = false; RestartExplorerAsync(); return; }
                _restartAgain = false;
            });
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    void StartTimerCore(nuint id, TimeSpan delay) => PInvoke.SetTimer(_window!.Handle, id, (uint)delay.TotalMilliseconds, null);

    static void RunLogged(string what, Action action)
    {
        try { action(); }
        catch (Exception e) { Log.Write($"{what} failed: {e.Message}"); }
    }
}
