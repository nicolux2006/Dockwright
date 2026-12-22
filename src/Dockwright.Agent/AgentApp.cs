using System.Diagnostics;
using Dockwright.Agent.Modules.DockWake;
using Dockwright.Agent.Shell;
using Dockwright.Core;
using Dockwright.Core.Ipc;
using Dockwright.Core.Settings;
using Windows.Win32;

namespace Dockwright.Agent;

/// <summary>Tray icon, menu, settings window connection, updates and module lifetime.</summary>
sealed unsafe class AgentApp : IAgentServices
{
    public static readonly string WindowName = "Dockwright" + InstanceName.Suffix;
    /// <summary>Sent by a second instance.</summary>
    public static readonly uint OpenSettingsMessage = PInvoke.RegisterWindowMessage("DockwrightOpenSettings");

    const uint TrayMessage = PInvoke.WM_APP + 2, KeySelect = PInvoke.NIN_SELECT + 1, AnyProcess = uint.MaxValue;
    const nuint UpdateTimer = 1;
    const int MaxRecent = 20;
    static readonly TimeSpan FirstUpdateCheck = TimeSpan.FromMinutes(5), UpdateInterval = TimeSpan.FromDays(1);

    readonly SettingsStore _store = new(Path.Combine(Log.Folder, "settings.json"));
    readonly MessageWindow _window;
    readonly TrayIcon _tray;
    readonly ModuleHost _host;
    readonly DockWakeModule _dockWake;
    readonly SettingsPipe _pipe;
    readonly uint _taskbarCreated = PInvoke.RegisterWindowMessage("TaskbarCreated");
    readonly List<RecentAction> _recent = [];
    Action _onBalloonClick = () => { };
    int _activate;
    bool _showSetup, _statusPending;
    UpdatePhase _update;
    string? _updateVersion;

    public AppSettings Settings { get; }
    public bool DryRun { get; }

    public AgentApp(bool dryRun)
    {
        DryRun = dryRun;
        Settings = _store.Load();
        Strings.SetLanguage(Settings.Language);
        MenuTheme.Apply(Settings.Theme);
        _window = new MessageWindow(WindowName, OnMessage);
        _tray = new TrayIcon(_window.Handle, TrayMessage);
        _dockWake = new DockWakeModule(this);
        // Compiled-in modules; see docs/adding-a-module.md.
        _host = new ModuleHost([_dockWake], Log.Write);
        _pipe = new SettingsPipe(r => _window.Post(() => OnRequest(r)), () => _window.Post(SendState), () => _window.Post(OnSettingsClosed));
    }

    public void Run(bool openSettings)
    {
        if (Settings.SetupDone && Updater.PendingVersion() is { } version)
        {
            if (!DryRun && Settings.AutoUpdate && !Updater.ForAllUsers && Updater.Install(version, automatic: true)) return;
            (_update, _updateVersion) = (Updater.IsInstalled ? UpdatePhase.Ready : UpdatePhase.Available, version);
        }
        ShowStatus();
        Log.Write($"tray icon ready {(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds:0} ms after process start");
        if (!DryRun) Guard("autostart", Autostart.RepairPath);
        _host.SetEnabled(_dockWake.Id, Settings.DockWake.Enabled);
        ScheduleUpdateCheck(FirstUpdateCheck);
        ShowStatus();
        if (openSettings || !Settings.SetupDone) OpenSettings();
        MessageWindow.RunLoop();
        _tray.Dispose();
        Log.Write("exit");
    }

    nint? OnMessage(uint message, nuint wParam, nint lParam)
    {
        if (message == _taskbarCreated) { _tray.Recreate(); return 0; }
        if (message == OpenSettingsMessage) { OpenSettings(); return 0; }
        switch (message)
        {
            // Notify icon version 4: the event is in the low word.
            case TrayMessage:
                switch ((uint)(lParam & 0xFFFF))
                {
                    case PInvoke.WM_CONTEXTMENU: ShowMenu(); break;
                    case PInvoke.WM_LBUTTONDBLCLK or KeySelect: OpenSettings(); break;
                    case PInvoke.NIN_BALLOONUSERCLICK: _onBalloonClick(); break;
                }
                return 0;
            case PInvoke.WM_TIMER when wParam == UpdateTimer:
                if (Settings.AutoUpdate) CheckForUpdate();
                ScheduleUpdateCheck(UpdateInterval);
                return 0;
            case PInvoke.WM_SETTINGCHANGE:
                MenuTheme.Apply(Settings.Theme);
                ShowStatus();
                return null;
            // Asks the agent to exit, for example from an installer.
            case PInvoke.WM_CLOSE:
                Exit();
                return 0;
            case PInvoke.WM_ENDSESSION when wParam != 0:
                Log.Write("session ends");
                _host.StopAll(sessionEnding: true);
                return 0;
        }
        return null;
    }

    void ShowMenu()
    {
        var entries = new List<MenuEntry> { new(Settings.SetupDone ? Strings.Settings : Strings.ContinueSetup, OpenSettings, Default: true), new(null) };
        foreach (var module in _host.Running)
        {
            _host.Guard(module, "menu", () =>
            {
                entries.Add(new($"{module.Name}: {module.Status}"));
                entries.AddRange(module.MenuItems.Select(i => new MenuEntry(i.Text, i.Invoke is { } run ? () => _host.Guard(module, i.Text, run) : null, i.Checked)));
            });
            entries.Add(new(null));
        }
        if (_update == UpdatePhase.Ready) entries.Add(new(Strings.InstallUpdate(_updateVersion!), InstallUpdate));
        entries.Add(new(Strings.Exit, Exit));
        PopupMenu.Show(_window.Handle, entries);
    }

    public void Exit()
    {
        _host.StopAll(sessionEnding: false);
        PInvoke.PostQuitMessage(0);
    }

    public void SaveSettings() => Guard("saving the settings", () => _store.Save(Settings));

    public void Recent(string text)
    {
        _recent.Insert(0, new(DateTimeOffset.Now, text));
        if (_recent.Count > MaxRecent) _recent.RemoveAt(MaxRecent);
        StatusChanged();
    }

    /// <summary>Several changes in a row lead to one refresh.</summary>
    public void StatusChanged()
    {
        if (_statusPending) return;
        _statusPending = true;
        _window.Post(() => { _statusPending = false; ShowStatus(); });
    }

    void ShowStatus()
    {
        _tray.Update(_dockWake.Active, $"Dockwright{(DryRun ? " (dry run)" : "")}\n{string.Join('\n', _host.Running.Select(m => $"{m.Name}: {m.Status}"))}");
        SendState();
    }

    public void Notify(string title, string text) => Notify(title, text, OpenSettings);

    void Notify(string title, string text, Action onClick)
    {
        Log.Write($"notification: {text}");
        _onBalloonClick = onClick;
        if (Settings.Notifications) _tray.Notify(title, text);
    }

    static void Guard(string what, Action action)
    {
        try { action(); }
        catch (Exception e) { Log.Write($"{what} failed: {e.Message}"); }
    }

    // --- settings window

    void OpenSettings()
    {
        // The click on the tray icon gives us the right to bring a window to the front; pass it on.
        PInvoke.AllowSetForegroundWindow(AnyProcess);
        if (_pipe.Connected)
        {
            _activate++;
            SendState();
            return;
        }
        _pipe.Listen();
        var path = Path.Combine(AppContext.BaseDirectory, "Settings", "Dockwright.Settings.exe");
        if (!File.Exists(path)) { Notify("Dockwright", Strings.SettingsMissing, () => { }); return; }
        Guard("opening the settings window", () => Process.Start(new ProcessStartInfo(path) { UseShellExecute = false })?.Dispose());
    }

    void OnSettingsClosed()
    {
        _showSetup = false;
        _dockWake.Tracker?.CancelLearning();
    }

    void SendState()
    {
        if (!_pipe.Connected) return;
        var tracker = _dockWake.Tracker;
        _pipe.Send(new PipeState
        {
            Settings = Settings,
            Version = Updater.Current.ToString(3),
            Autostart = Autostart.IsEnabled,
            Docked = _dockWake.Docked,
            Paused = _dockWake.Paused,
            OnBattery = PowerEvents.Read().OnBattery,
            PolicyManaged = _dockWake.PolicyManaged,
            TimeoutsManaged = _dockWake.TimeoutsManaged,
            Status = _host.Running.Contains(_dockWake) ? _dockWake.Status : Strings.ModuleOff,
            DockId = tracker?.Current?.Id,
            FoundName = tracker?.Finding?.Name,
            FoundCertain = tracker?.Finding?.Confidence == Core.DockWake.DockConfidence.Certain,
            ShowSetup = _showSetup || !Settings.SetupDone,
            Learn = tracker?.Learn ?? LearnPhase.None,
            Candidates = tracker?.Candidates ?? [],
            Update = _update,
            UpdateVersion = _updateVersion,
            Recent = _recent,
            Activate = _activate,
            DryRun = DryRun,
            Portable = !Updater.IsInstalled,
            ForAllUsers = Updater.ForAllUsers,
        });
    }

    void OnRequest(PipeRequest r)
    {
        Log.Write($"settings window: {r.Command}");
        Guard(r.Command.ToString(), () => Execute(r));
        ShowStatus();
    }

    void Execute(PipeRequest r)
    {
        var tracker = _dockWake.Tracker;
        switch (r.Command)
        {
            case PipeCommand.SetOptions when r.Options is { } o:
                Settings.DockWake.Options = o.Normalize();
                SaveSettings();
                _dockWake.OptionsChanged();
                break;
            case PipeCommand.SetGeneral when r.General is { } g:
                Settings.Language = g.Language is "de" or "en" ? g.Language : null;
                Settings.Theme = g.Theme is "light" or "dark" ? g.Theme : null;
                MenuTheme.Apply(Settings.Theme);
                (Settings.Notifications, Settings.AutoUpdate) = (g.Notifications, g.AutoUpdate);
                Strings.SetLanguage(Settings.Language);
                SaveSettings();
                break;
            case PipeCommand.SetAutostart when r.Flag is { } on:
                if (DryRun) Log.Write($"dry run: autostart := {on}");
                else Autostart.Set(on);
                break;
            case PipeCommand.SetModuleEnabled when r.Flag is { } on:
                Settings.DockWake.Enabled = on;
                SaveSettings();
                _host.SetEnabled(_dockWake.Id, on);
                break;
            case PipeCommand.SetDetectDocks when r.Flag is { } on:
                Settings.DockWake.DetectDocks = on;
                SaveSettings();
                tracker?.DetectionChanged();
                break;
            case PipeCommand.RestartExplorer: _dockWake.RestartNow(); break;
            case PipeCommand.Pause: _dockWake.Pause(r.Minutes is { } m ? TimeSpan.FromMinutes(Math.Clamp(m, 1, 1440)) : null); break;
            case PipeCommand.Unpause: _dockWake.Unpause(); break;
            case PipeCommand.RenameDock: tracker?.Rename(r.Id, r.Text); break;
            case PipeCommand.EnableDock when r.Flag is { } on: tracker?.Enable(r.Id, on); break;
            case PipeCommand.RemoveDock: tracker?.Remove(r.Id); break;
            case PipeCommand.ConfirmDock: tracker?.Decide(r.Id, true); break;
            case PipeCommand.RejectDock: tracker?.Decide(r.Id, false); break;
            case PipeCommand.LearnStart: tracker?.StartLearning(); break;
            case PipeCommand.LearnUndocked: tracker?.DockIsUnplugged(); break;
            case PipeCommand.LearnSave: tracker?.SaveLearned(r.Text, r.Devices); break;
            case PipeCommand.LearnCancel: tracker?.CancelLearning(); break;
            case PipeCommand.ShowSetup: _showSetup = true; break;
            case PipeCommand.FinishSetup: FinishSetup(); break;
            case PipeCommand.CheckUpdate when Settings.SetupDone: CheckForUpdate(); break;
            case PipeCommand.InstallUpdate: InstallUpdate(); break;
            case PipeCommand.OpenLog: Process.Start(new ProcessStartInfo("notepad.exe", [Log.FilePath]) { UseShellExecute = false })?.Dispose(); break;
        }
    }

    void FinishSetup()
    {
        _showSetup = false;
        if (Settings.SetupDone) return;
        Settings.SetupDone = true;
        SaveSettings();
        Log.Write("setup finished");
        // Starting again takes over the current state like a program start: no Explorer restart.
        _host.SetEnabled(_dockWake.Id, false);
        _host.SetEnabled(_dockWake.Id, Settings.DockWake.Enabled);
        ScheduleUpdateCheck(FirstUpdateCheck);
    }

    // --- updates

    void ScheduleUpdateCheck(TimeSpan delay)
    {
        if (Settings.SetupDone) PInvoke.SetTimer(_window.Handle, UpdateTimer, (uint)delay.TotalMilliseconds, null);
    }

    void CheckForUpdate()
    {
        if (_update is UpdatePhase.Checking) return;
        var process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["--update"]) { UseShellExecute = false });
        if (process is null) return;
        var known = _updateVersion;
        _update = UpdatePhase.Checking;
        ShowStatus();
        process.EnableRaisingEvents = true;
        process.Exited += (_, _) =>
        {
            var result = (Updater.Result)process.ExitCode;
            process.Dispose();
            _window.Post(() =>
            {
                _updateVersion = result is Updater.Result.Ready or Updater.Result.Available ? Updater.PendingVersion() : null;
                _update = result switch
                {
                    Updater.Result.UpToDate => UpdatePhase.UpToDate,
                    Updater.Result.Ready when _updateVersion is not null => UpdatePhase.Ready,
                    Updater.Result.Available when _updateVersion is not null => UpdatePhase.Available,
                    _ => UpdatePhase.Failed,
                };
                Log.Write($"update check: {_update} {_updateVersion}");
                if (_updateVersion is { } version && version != known)
                {
                    if (_update == UpdatePhase.Ready && Updater.ForAllUsers) Notify("Dockwright", Strings.UpdateReadyForAll(version), InstallUpdate);
                    else if (_update == UpdatePhase.Ready) Notify("Dockwright", Strings.UpdateReady(version));
                    else Notify("Dockwright", Strings.UpdateAvailable(version), () => Process.Start(new ProcessStartInfo(Updater.ReleasePage) { UseShellExecute = true })?.Dispose());
                }
                ShowStatus();
            });
        };
    }

    void InstallUpdate()
    {
        if (_update != UpdatePhase.Ready || _updateVersion is null) return;
        if (DryRun) { Log.Write("dry run: install update"); return; }
        // The installer asks us to exit.
        if (!Updater.Install(_updateVersion, automatic: false)) _update = UpdatePhase.Failed;
    }
}
