using System.Diagnostics;
using Traywright.Agent.Shell;
using Traywright.Core;
using Traywright.Core.DockWake;
using Traywright.Core.Settings;
using Windows.Win32;
using Windows.Win32.System.Power;

namespace Traywright.Agent.Modules.DockWake;

/// <summary>What a module may use of the agent.</summary>
interface IAgentServices
{
    AppSettings Settings { get; }
    bool DryRun { get; }
    void SaveSettings();
    void Exit();
    void Notify(string title, string text);
    /// <summary>Tray icon, tooltip or menu may look different now.</summary>
    void StatusChanged();
}

/// <summary>Feeds Windows events into <see cref="DockWakeMachine"/> and executes its effects.</summary>
sealed unsafe class DockWakeModule(IAgentServices agent) : IModule
{
    static readonly TimeSpan LearnSettleTime = TimeSpan.FromSeconds(6);
    const nuint LearnTimer = 100;

    DockWakeMachine _machine = new();
    MessageWindow? _window;
    PowerEvents? _powerEvents;
    PowerKeeper? _power;
    DeviceWatcher? _devices;
    LidOverrideManager? _lid;
    Process? _watchdog;
    DockProfile? _dock;
    List<DeviceInfo>? _undockedDevices;
    bool _learning, _restarting, _restartAgain, _started;
    int _deviceEventPending;

    DockWakeSettings Settings => agent.Settings.DockWake;

    public string Id => "dockwake";
    public string Name => "DockWake";
    public bool Active => _machine.Docked && !_machine.Paused;
    public string Status => _machine.Paused ? Strings.PausedStatus
        : _machine.Docked ? Strings.Docked(_dock?.Name)
        : Settings.Docks.Count == 0 ? Strings.NoDock : Strings.Undocked;

    public IReadOnlyList<ModuleMenuItem> MenuItems =>
    [
        new(Strings.RestartExplorer, () => Feed(new ManualRestart())),
        .. _machine.Paused
            ? (ModuleMenuItem[])[new(Strings.Unpause, () => Feed(new Unpause()))]
            : [new(Strings.PauseHour, () => Feed(new Pause(TimeSpan.FromHours(1)))), new(Strings.PauseUntilRestart, () => Feed(new Pause(null)))],
        .. _learning
            ? (ModuleMenuItem[])[.. _undockedDevices is null ? [new ModuleMenuItem(Strings.LearnUndocked, LearnUndocked)] : (ModuleMenuItem[])[], new(Strings.LearnCancel, StopLearning)]
            : [new(Strings.Learn, StartLearning)],
    ];

    public void Start()
    {
        _machine = new();
        _window = new MessageWindow("Traywright DockWake", OnMessage);
        ILidPolicy policy = agent.DryRun ? new DryLidPolicy(new WindowsLidPolicy()) : new WindowsLidPolicy();
        _lid = new LidOverrideManager(policy, agent.DryRun ? new MemoryBackupStore() : new GuardedBackupStore());
        if (_lid.Recover()) Log.Write("lid values of an earlier crash restored");
        if (policy.IsManagedByPolicy) { Log.Write("lid action is managed by group policy"); agent.Notify(Name, Strings.PolicyManaged); }
        _power = new PowerKeeper();
        if (!agent.DryRun) StartWatchdog();

        var lidClosed = LidState.IsClosed();
        // From here on changes are reported; the state read below is the baseline.
        _devices = new DeviceWatcher(OnDevicesChanged);
        _powerEvents = new PowerEvents(_window.Handle);
        _dock = FindDock();
        var (onBattery, percent) = PowerEvents.Read();
        _started = true;
        Feed(new Started(Settings.Options, _dock is not null, lidClosed, onBattery, percent));
    }

    public void Stop(bool sessionEnding)
    {
        StopLearning();
        if (_started) Feed(new Stopping(sessionEnding));
        _started = false;
        FileOperations.StopWatching();
        _devices?.Dispose();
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
        (_devices, _powerEvents, _power, _window, _lid) = (null, null, null, null, null);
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
            case PInvoke.WM_TIMER when wParam == LearnTimer:
                PInvoke.KillTimer(_window!.Handle, wParam);
                FinishLearning();
                return 0;
            case PInvoke.WM_TIMER:
                var timer = (TimerId)(int)(wParam - 1);
                PInvoke.KillTimer(_window!.Handle, wParam);
                // Never decide on a stale device list.
                if (timer is TimerId.Debounce or TimerId.ResumeSettle) ObserveDock();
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
                ObserveDock();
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
                else RunLogged("lid refresh", () => _lid!.Refresh());
                break;
        }
    }

    // Runs on a system thread; a dock causes dozens of events, one scan at a time is enough.
    void OnDevicesChanged()
    {
        if (Interlocked.Exchange(ref _deviceEventPending, 1) == 1) return;
        _window?.Post(() =>
        {
            Volatile.Write(ref _deviceEventPending, 0);
            if (!_started) return;
            ObserveDock();
            if (_learning && _undockedDevices is not null) StartTimerCore(LearnTimer, LearnSettleTime);
        });
    }

    DockProfile? FindDock()
    {
        var present = DeviceQuery.PresentDockDevices();
        if (!_started) Log.Write($"{Settings.Docks.Count} docks known, {present.Count} USB devices present");
        return DockMatcher.Find(Settings.Docks, present);
    }

    void ObserveDock()
    {
        var dock = FindDock();
        if (dock is not null) _dock = dock;
        Feed(new DockObserved(dock is not null));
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
        }
        agent.StatusChanged();
    }

    void Execute(DockWakeEffect effect)
    {
        switch (effect)
        {
            case StartTimer t: StartTimerCore((nuint)t.Timer + 1, t.Delay); break;
            case CancelTimer t: PInvoke.KillTimer(_window!.Handle, (nuint)t.Timer + 1); break;
            case KeepAwake k: _power!.Set(k.System, k.Display); break;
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

    // --- learning through notifications, until the settings window exists

    void StartLearning()
    {
        _learning = true;
        agent.Notify(Name, Strings.LearnStep1);
    }

    void LearnUndocked()
    {
        _undockedDevices = DeviceQuery.PresentDevices();
        Log.Write($"learning: {_undockedDevices.Count} devices without dock");
        agent.Notify(Name, Strings.LearnStep2);
    }

    void StopLearning()
    {
        (_learning, _undockedDevices) = (false, null);
        if (_window is not null) PInvoke.KillTimer(_window.Handle, LearnTimer);
    }

    void FinishLearning()
    {
        if (_undockedDevices is not { } before) return;
        var candidates = DockLearning.Compare(before, DeviceQuery.PresentDevices());
        foreach (var c in candidates) Log.Write($"learning: {(c.Suggested ? "+" : "-")} {c.Fingerprint}");
        var devices = candidates.Where(c => c.Suggested).Select(c => c.Fingerprint).ToList();
        if (devices.Count == 0)
        {
            if (candidates.Count > 0) agent.Notify(Name, Strings.LearnNothing);
            return;
        }
        var dock = new DockProfile { Id = Guid.NewGuid().ToString("N"), Name = Strings.DockName(Settings.Docks.Count + 1), Devices = devices };
        Settings.Docks.Add(dock);
        agent.SaveSettings();
        StopLearning();
        agent.Notify(Name, Strings.LearnDone(dock.Name, devices.Count));
        ObserveDock();
    }
}
