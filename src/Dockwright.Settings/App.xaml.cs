using System.Diagnostics;
using Dockwright.Core.Ipc;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Dockwright.Settings;

public partial class App : Application
{
    MainWindow? _window;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => WriteCrash(e.Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var ui = DispatcherQueue.GetForCurrentThread();
        AgentLink.StateReceived += s => ui.TryEnqueue(() => OnState(s));
        AgentLink.Closed += connected => ui.TryEnqueue(() =>
        {
            // Started by hand: the agent opens this window itself, connected to it.
            if (!connected) StartAgent();
            Exit();
        });
        AgentLink.Connect();
    }

    void OnState(PipeState state)
    {
        S.SetLanguage(state.Settings.Language);
        // Created with the first state, so the window never shows wrong values.
        if (_window is null)
        {
            _window = new MainWindow();
            _window.Apply(state);
            _window.Activate();
        }
        else _window.Apply(state);
    }

    static void StartAgent()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "..", "Dockwright.exe");
        if (File.Exists(path)) Process.Start(new ProcessStartInfo(path, ["--settings"]) { UseShellExecute = false });
    }

    static void WriteCrash(Exception e)
    {
        var folder = Environment.GetEnvironmentVariable("DOCKWRIGHT_DATA") is { Length: > 0 } f ? f
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dockwright");
        try { File.AppendAllText(Path.Combine(folder, "settings-window.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {e}\n"); }
        catch (IOException) { }
    }
}
