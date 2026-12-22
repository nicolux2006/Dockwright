using Dockwright.Agent.Shell;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Dockwright.Agent;

/// <summary>Talks to the agent that is already running in this session.</summary>
static class RunningAgent
{
    const uint AnyProcess = uint.MaxValue;
    static readonly TimeSpan QuitTimeout = TimeSpan.FromSeconds(15);

    static HWND Window => PInvoke.FindWindow(MessageWindow.ClassName, AgentApp.WindowName);

    public static void OpenSettings()
    {
        PInvoke.AllowSetForegroundWindow(AnyProcess);
        PInvoke.PostMessage(Window, AgentApp.OpenSettingsMessage, 0, 0);
    }

    /// <summary>Asks it to exit, which restores the lid values, and waits. 1 if it is still there.</summary>
    public static int Quit()
    {
        using var single = new Mutex(false, @"Local\Dockwright");
        if (!Window.IsNull) PInvoke.PostMessage(Window, PInvoke.WM_CLOSE, 0, 0);
        try
        {
            if (!single.WaitOne(QuitTimeout)) return 1;
        }
        catch (AbandonedMutexException) { }
        single.ReleaseMutex();
        return 0;
    }
}
