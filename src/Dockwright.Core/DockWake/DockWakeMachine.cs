namespace Dockwright.Core.DockWake;

/// <summary>
/// All DockWake decisions. Knows no clock and no Win32: feed events in, execute the returned
/// effects in order. Not thread-safe; call it from one thread.
/// </summary>
public sealed class DockWakeMachine
{
    static readonly TimeSpan ResumeSettleTime = TimeSpan.FromSeconds(3);

    enum LidWait
    {
        None,
        /// <summary>Lid closed on battery without a dock.</summary>
        Grace,
        /// <summary>Short delay after undocking, resuming or starting with a closed lid.</summary>
        Short,
        /// <summary>Timer stopped because a dock showed up or the machine sleeps; not decided yet.</summary>
        Held,
    }

    readonly List<DockWakeEffect> _effects = [];
    DockWakeOptions _options = new();
    bool _running, _paused, _suspended, _settling;
    bool _observed, _debouncing;
    bool _onBattery;
    int? _battery;
    LidWait _lidWait;
    bool _holdScope;
    bool _restartDeferred;
    KeepAwake _awake = new(false);
    SetDockRules _rules = SetDockRules.None;
    LidScope _scope = LidScope.None;

    public bool Docked { get; private set; }
    public bool LidClosed { get; private set; }
    public bool Paused => _paused;
    public bool RestartDeferred => _restartDeferred;

    bool LowBattery => _onBattery && _battery < DockWakeOptions.LowBatteryPercent;
    bool LidTimerRunning => _lidWait is LidWait.Grace or LidWait.Short;

    public IReadOnlyList<DockWakeEffect> Handle(DockWakeEvent e)
    {
        _effects.Clear();
        if (_running || e is Started) Dispatch(e);
        return [.. _effects];
    }

    void Dispatch(DockWakeEvent e)
    {
        switch (e)
        {
            case Started s:
                _running = true;
                _options = s.Options.Normalize();
                _observed = s.Docked;
                (LidClosed, _onBattery, _battery) = (s.LidClosed, s.OnBattery, s.BatteryPercent);
                Adopt();
                break;
            case DockObserved d: OnObserved(d.Present); break;
            case DockListChanged d: OnListChanged(d.Present); break;
            case LidChanged l: OnLid(l.Closed); break;
            case PowerChanged p:
                (_onBattery, _battery) = (p.OnBattery, p.BatteryPercent);
                if (_lidWait == LidWait.Grace && LowBattery) { Emit(new CancelTimer(TimerId.Lid)); PerformLidAction(); }
                break;
            case Suspending: OnSuspending(); break;
            case Resumed:
                _suspended = false;
                _settling = true;
                Emit(new StartTimer(TimerId.ResumeSettle, ResumeSettleTime));
                break;
            case TimerElapsed t: OnTimer(t.Timer); break;
            case OptionsChanged o: OnOptions(o.Options.Normalize()); break;
            case ManualRestart: RequestRestart(); break;
            case ExplorerBusy when !_restartDeferred:
                _restartDeferred = true;
                Emit(new Notify(Notice.RestartDeferred));
                Emit(new WatchFileOperations());
                break;
            case FileOperationsFinished when _restartDeferred:
                _restartDeferred = false;
                RequestRestart();
                break;
            case Pause p: OnPause(p.Duration); break;
            case Unpause when _paused:
                Emit(new CancelTimer(TimerId.Pause));
                EndPause();
                break;
            case Stopping s:
                Release(performLidAction: !s.SessionEnding, () => _running = false);
                break;
        }
    }

    // --- dock

    void OnObserved(bool present)
    {
        if (present == _observed) return;
        _observed = present;
        if (_suspended || _settling) return;

        if (present == Docked)
        {
            _debouncing = false;
            Emit(new CancelTimer(TimerId.Debounce));
        }
        else StartDebounce();

        if (present && LidTimerRunning)
        {
            Emit(new CancelTimer(TimerId.Lid));
            _lidWait = LidWait.Held;
        }
        else if (!present && !Docked && _lidWait == LidWait.Held) StartLidTimer(LidWait.Short);
    }

    void StartDebounce()
    {
        _debouncing = true;
        Emit(new StartTimer(TimerId.Debounce, TimeSpan.FromSeconds(_options.DebounceSeconds)));
    }

    void CommitDockState()
    {
        Docked = _observed;
        if (_paused) return;
        if (Docked)
        {
            _lidWait = LidWait.None;
            _holdScope = false;
            if (_options.RestartOnDock) RequestRestart();
            ApplyAwake();
        }
        else
        {
            // The original values stay overridden until the delay is over.
            var wait = LidClosed && _options.StayAwakeLidClosed;
            _holdScope = wait;
            if (wait) _lidWait = LidWait.Short;
            ApplyAwake();
            if (_options.RestartOnUndock) RequestRestart();
            if (wait) StartLidTimer(LidWait.Short);
        }
        ApplyScope();
    }

    void OnListChanged(bool present)
    {
        _observed = present;
        if (_debouncing) { _debouncing = false; Emit(new CancelTimer(TimerId.Debounce)); }
        if (_paused) { Docked = present; return; }
        if (present)
        {
            if (LidTimerRunning) Emit(new CancelTimer(TimerId.Lid));
            _lidWait = LidWait.None;
            _holdScope = false;
        }
        Adopt();
    }

    /// <summary>Takes over the current state without an Explorer restart.</summary>
    void Adopt()
    {
        Docked = _observed;
        ApplyAwake();
        ApplyScope();
        GuardClosedLid();
    }

    // --- lid

    void OnLid(bool closed)
    {
        if (closed == LidClosed) return;
        LidClosed = closed;
        if (_paused) return;
        if (!closed)
        {
            if (LidTimerRunning) Emit(new CancelTimer(TimerId.Lid));
            _lidWait = LidWait.None;
            _holdScope = false;
            ApplyAwake();
            ApplyScope();
            return;
        }
        if (Docked || !_onBattery || !_options.GraceEnabled) return;
        if (_options.LockOnLidClose) Emit(new LockSession());
        if (_observed && _debouncing) { _lidWait = LidWait.Held; ApplyAwake(); }
        else if (LowBattery) PerformLidAction();
        else StartLidTimer(LidWait.Grace);
    }

    /// <summary>
    /// Running with a closed lid on battery without a dock (after start or a spurious wake in a bag):
    /// Windows will not act because the lid action is overridden, so we have to.
    /// </summary>
    void GuardClosedLid()
    {
        if (LidTimerRunning || Docked || _observed || !LidClosed) return;
        if (_lidWait == LidWait.Held || (_onBattery && _options.GraceEnabled)) StartLidTimer(LidWait.Short);
    }

    void StartLidTimer(LidWait kind)
    {
        _lidWait = kind;
        ApplyAwake();
        Emit(new StartTimer(TimerId.Lid, kind == LidWait.Grace
            ? TimeSpan.FromMinutes(_options.GraceMinutes)
            : TimeSpan.FromSeconds(_options.UndockDelaySeconds)));
    }

    void PerformLidAction()
    {
        _lidWait = LidWait.None;
        _holdScope = false;
        ApplyAwake();
        Emit(new PerformOriginalLidAction(_onBattery));
        ApplyScope();
    }

    // --- suspend and resume

    void OnSuspending()
    {
        _suspended = true;
        if (_settling) { _settling = false; Emit(new CancelTimer(TimerId.ResumeSettle)); }
        if (_debouncing) { _debouncing = false; Emit(new CancelTimer(TimerId.Debounce)); }
        if (LidTimerRunning) { _lidWait = LidWait.Held; Emit(new CancelTimer(TimerId.Lid)); }
    }

    void OnTimer(TimerId timer)
    {
        switch (timer)
        {
            case TimerId.Debounce when _debouncing:
                _debouncing = false;
                CommitDockState();
                break;
            case TimerId.ResumeSettle when _settling:
                _settling = false;
                if (_observed != Docked) StartDebounce();
                else if (!_paused) GuardClosedLid();
                break;
            case TimerId.Lid when LidTimerRunning:
                PerformLidAction();
                break;
            case TimerId.Pause when _paused:
                EndPause();
                break;
        }
    }

    // --- options, pause, stop

    void OnOptions(DockWakeOptions options)
    {
        _options = options;
        if (_paused) return;
        if (_lidWait == LidWait.Grace && !options.GraceEnabled)
        {
            Emit(new CancelTimer(TimerId.Lid));
            PerformLidAction();
        }
        ApplyAwake();
        ApplyScope();
    }

    void OnPause(TimeSpan? duration)
    {
        if (_paused) Emit(new CancelTimer(TimerId.Pause));
        else Release(performLidAction: true, () => _paused = true);
        if (duration is { } d) Emit(new StartTimer(TimerId.Pause, d));
    }

    void EndPause()
    {
        _paused = false;
        if (_debouncing) { _debouncing = false; Emit(new CancelTimer(TimerId.Debounce)); }
        Adopt();
    }

    /// <summary>Gives everything back to Windows, then finishes a lid action that was still waiting.</summary>
    void Release(bool performLidAction, Action enterState)
    {
        var pending = _lidWait != LidWait.None && LidClosed && !Docked && !_observed;
        if (LidTimerRunning) Emit(new CancelTimer(TimerId.Lid));
        _lidWait = LidWait.None;
        _holdScope = false;
        enterState();
        ApplyAwake();
        ApplyScope();
        if (pending && performLidAction) Emit(new PerformOriginalLidAction(_onBattery));
    }

    // --- output

    void RequestRestart()
    {
        if (!_restartDeferred) Emit(new RestartExplorer());
    }

    void ApplyAwake()
    {
        var active = _running && !_paused;
        var atDock = active && Docked;
        var wanted = new KeepAwake((atDock && _options.NeverSleepsAtDock) || (active && _lidWait != LidWait.None));
        if (wanted != _awake) Emit(_awake = wanted);

        // "Never sleep" is the power request above, which Windows drops by itself if this program dies.
        var rules = atDock ? new SetDockRules(_options.DockDisplayMinutes, _options.NeverSleepsAtDock ? null : _options.DockSleepMinutes, _options.DockLockMinutes) : SetDockRules.None;
        if (rules != _rules) Emit(_rules = rules);
    }

    void ApplyScope()
    {
        if (_holdScope) return;
        var wanted = !_running || _paused ? LidScope.None
            : Docked ? (_options.StayAwakeLidClosed ? LidScope.AcAndDc : LidScope.None)
            : _options.GraceEnabled ? LidScope.Dc : LidScope.None;
        if (wanted == _scope) return;
        _scope = wanted;
        Emit(new SetLidOverride(wanted));
    }

    void Emit(DockWakeEffect e) => _effects.Add(e);
}
