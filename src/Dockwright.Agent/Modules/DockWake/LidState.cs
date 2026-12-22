using Dockwright.Agent.Shell;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Power;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Dockwright.Agent.Modules.DockWake;

static unsafe class LidState
{
    /// <summary>
    /// Windows has no direct query; it reports the current state right after registering. Messages of
    /// this thread are pumped for a moment, so only use it where no other window depends on them.
    /// </summary>
    public static bool IsClosed()
    {
        var closed = false;
        var known = false;
        using var window = new MessageWindow("Dockwright lid query", (message, wParam, lParam) =>
        {
            if (message != PInvoke.WM_POWERBROADCAST || wParam != PInvoke.PBT_POWERSETTINGCHANGE) return null;
            var setting = (POWERBROADCAST_SETTING*)lParam;
            if (setting->PowerSetting != PInvoke.GUID_LIDSWITCH_STATE_CHANGE) return null;
            closed = *(uint*)&setting->Data == 0;
            known = true;
            return 1;
        });
        var id = PInvoke.GUID_LIDSWITCH_STATE_CHANGE;
        var registration = PInvoke.RegisterPowerSettingNotification((HANDLE)(nint)window.Handle.Value, &id, 0);
        for (var i = 0; i < 100 && !known; i++)
        {
            MSG m;
            while (PInvoke.PeekMessage(&m, HWND.Null, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_REMOVE)) PInvoke.DispatchMessage(&m);
            if (!known) Thread.Sleep(10);
        }
        PInvoke.UnregisterPowerSettingNotification(registration);
        return closed;
    }
}
