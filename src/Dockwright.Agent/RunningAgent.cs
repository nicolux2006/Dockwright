using System.Diagnostics;
using Dockwright.Core;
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

    /// <summary>
    /// Asks it to exit, which restores the power settings, and waits. 1 if it is still there. With
    /// <paramref name="allUsers"/> also 2 if it runs in the session of another user, whom we cannot ask.
    /// </summary>
    public static int Quit(bool allUsers = false)
    {
        if (!Window.IsNull) PInvoke.PostMessage(Window, PInvoke.WM_CLOSE, 0, 0);
        try
        {
            using var single = new Mutex(false, @"Local\Dockwright" + InstanceName.Suffix);
            try { if (!single.WaitOne(QuitTimeout)) return 1; }
            catch (AbandonedMutexException) { }
            single.ReleaseMutex();
        }
        // The administrator account of the installer may not open the mutex of the signed-in user.
        catch (UnauthorizedAccessException)
        {
            var end = Environment.TickCount64 + (long)QuitTimeout.TotalMilliseconds;
            while (Others(sameSession: true) > 0)
            {
                if (Environment.TickCount64 > end) return 1;
                Thread.Sleep(100);
            }
        }
        return allUsers && Others(sameSession: false) > 0 ? 2 : 0;
    }

    static int Others(bool sameSession)
    {
        using var self = Process.GetCurrentProcess();
        var count = 0;
        foreach (var p in Process.GetProcessesByName("Dockwright"))
        {
            if (p.Id != self.Id && (p.SessionId == self.SessionId) == sameSession) count++;
            p.Dispose();
        }
        return count;
    }
}
