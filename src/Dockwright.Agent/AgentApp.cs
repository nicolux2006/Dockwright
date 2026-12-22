using Dockwright.Agent.Modules.DockWake;
using Dockwright.Agent.Shell;
using Dockwright.Core;
using Dockwright.Core.Settings;
using Windows.Win32;

namespace Dockwright.Agent;

/// <summary>Tray icon, menu and module lifetime.</summary>
sealed class AgentApp : IAgentServices
{
    const uint TrayMessage = PInvoke.WM_APP + 2;
    readonly SettingsStore _store = new(Path.Combine(Log.Folder, "settings.json"));
    readonly MessageWindow _window;
    readonly TrayIcon _tray;
    readonly ModuleHost _host;
    readonly DockWakeModule _dockWake;
    readonly uint _taskbarCreated = PInvoke.RegisterWindowMessage("TaskbarCreated");

    public AppSettings Settings { get; }
    public bool DryRun { get; }

    public AgentApp(bool dryRun)
    {
        DryRun = dryRun;
        Settings = _store.Load();
        Strings.SetLanguage(Settings.Language);
        _window = new MessageWindow("Dockwright", OnMessage);
        _tray = new TrayIcon(_window.Handle, TrayMessage);
        _dockWake = new DockWakeModule(this);
        // Compiled-in modules; see docs/adding-a-module.md.
        _host = new ModuleHost([_dockWake], Log.Write);
    }

    public void Run()
    {
        StatusChanged();
        Log.Write($"tray icon ready {(DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalMilliseconds:0} ms after process start");
        _host.SetEnabled(_dockWake.Id, Settings.DockWake.Enabled);
        StatusChanged();
        MessageWindow.RunLoop();
        _tray.Dispose();
        Log.Write("exit");
    }

    nint? OnMessage(uint message, nuint wParam, nint lParam)
    {
        if (message == _taskbarCreated) { _tray.Recreate(); return 0; }
        switch (message)
        {
            // Notify icon version 4: the event is in the low word.
            case TrayMessage when (uint)(lParam & 0xFFFF) is PInvoke.WM_CONTEXTMENU or PInvoke.NIN_SELECT or PInvoke.NIN_SELECT + 1:
                ShowMenu();
                return 0;
            case PInvoke.WM_SETTINGCHANGE:
                StatusChanged();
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
        var entries = new List<MenuEntry>();
        foreach (var module in _host.Running)
        {
            _host.Guard(module, "menu", () =>
            {
                entries.Add(new($"{module.Name}: {module.Status}"));
                entries.AddRange(module.MenuItems.Select(i => new MenuEntry(i.Text, i.Invoke is { } run ? () => _host.Guard(module, i.Text, run) : null, i.Checked)));
            });
            entries.Add(new(null));
        }
        entries.Add(new(Strings.Exit, Exit));
        PopupMenu.Show(_window.Handle, entries);
    }

    public void Exit()
    {
        _host.StopAll(sessionEnding: false);
        PInvoke.PostQuitMessage(0);
    }

    public void SaveSettings() => _store.Save(Settings);
    public void StatusChanged() => _tray.Update(_dockWake.Active, $"Dockwright{(DryRun ? " (dry run)" : "")}\n{string.Join('\n', _host.Running.Select(m => $"{m.Name}: {m.Status}"))}");
    public void Notify(string title, string text)
    {
        Log.Write($"notification: {text}");
        if (Settings.Notifications) _tray.Notify(title, text);
    }
}
