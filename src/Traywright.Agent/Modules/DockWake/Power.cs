using Microsoft.Win32;
using Traywright.Core.DockWake;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;
using Windows.Win32.System.Power;
using Windows.Win32.System.Registry;
using Windows.Win32.System.Shutdown;
using Windows.Win32.System.Threading;

namespace Traywright.Agent.Modules.DockWake;

/// <summary>Keeps the machine awake through a power request, which Windows drops if the process dies.</summary>
sealed unsafe class PowerKeeper : IDisposable
{
    readonly HANDLE _request;
    bool _system, _display;

    public PowerKeeper()
    {
        fixed (char* reason = Strings.PowerReason)
        {
            var context = new REASON_CONTEXT { Version = 0, Flags = POWER_REQUEST_CONTEXT_FLAGS.POWER_REQUEST_CONTEXT_SIMPLE_STRING };
            context.Reason.SimpleReasonString = reason;
            _request = PInvoke.PowerCreateRequest(&context);
        }
        if ((nint)_request.Value is 0 or -1) throw new InvalidOperationException("PowerCreateRequest failed");
    }

    public void Set(bool system, bool display)
    {
        Toggle(POWER_REQUEST_TYPE.PowerRequestSystemRequired, ref _system, system);
        Toggle(POWER_REQUEST_TYPE.PowerRequestDisplayRequired, ref _display, display);
    }

    void Toggle(POWER_REQUEST_TYPE type, ref bool current, bool wanted)
    {
        if (current == wanted) return;
        current = wanted;
        bool ok = wanted ? PInvoke.PowerSetRequest(_request, type) : PInvoke.PowerClearRequest(_request, type);
        if (!ok) Log.Write($"power request {type} -> {wanted} failed");
    }

    public void Dispose()
    {
        Set(false, false);
        PInvoke.CloseHandle(_request);
    }
}

/// <summary>The lid setting of the Windows power plans. Works without administrator rights.</summary>
sealed unsafe class WindowsLidPolicy : ILidPolicy
{
    static readonly string[] PolicyKeys = [$@"SOFTWARE\Policies\Microsoft\Power\PowerSettings\{PInvoke.GUID_LIDCLOSE_ACTION:D}"];

    public Guid ActiveScheme
    {
        get
        {
            Guid* scheme;
            Check(PInvoke.PowerGetActiveScheme(HKEY.Null, &scheme), "PowerGetActiveScheme");
            var result = *scheme;
            PInvoke.LocalFree((HLOCAL)(void*)scheme);
            return result;
        }
    }

    public bool IsManagedByPolicy => PolicyKeys.Any(k =>
    {
        using var key = Registry.LocalMachine.OpenSubKey(k);
        return key is { ValueCount: > 0 };
    });

    public bool SchemeExists(Guid scheme)
    {
        uint size = 0;
        return PInvoke.PowerReadFriendlyName(HKEY.Null, &scheme, null, null, null, &size) is WIN32_ERROR.ERROR_SUCCESS or WIN32_ERROR.ERROR_MORE_DATA;
    }

    public LidAction Read(Guid scheme, bool battery)
    {
        Guid group = PInvoke.GUID_SYSTEM_BUTTON_SUBGROUP, setting = PInvoke.GUID_LIDCLOSE_ACTION;
        uint value;
        if (battery) Check((WIN32_ERROR)PInvoke.PowerReadDCValueIndex(HKEY.Null, &scheme, &group, &setting, &value), "read DC");
        else Check(PInvoke.PowerReadACValueIndex(HKEY.Null, &scheme, &group, &setting, &value), "read AC");
        return (LidAction)value;
    }

    public void Write(Guid scheme, bool battery, LidAction action)
    {
        Guid group = PInvoke.GUID_SYSTEM_BUTTON_SUBGROUP, setting = PInvoke.GUID_LIDCLOSE_ACTION;
        if (battery) Check((WIN32_ERROR)PInvoke.PowerWriteDCValueIndex(HKEY.Null, &scheme, &group, &setting, (uint)action), "write DC");
        else Check(PInvoke.PowerWriteACValueIndex(HKEY.Null, &scheme, &group, &setting, (uint)action), "write AC");
        // Only takes effect once the plan is activated again.
        if (ActiveScheme == scheme) Check(PInvoke.PowerSetActiveScheme(HKEY.Null, &scheme), "PowerSetActiveScheme");
        Log.Write($"lid action {(battery ? "battery" : "mains")} := {action} in plan {scheme}");
    }

    static void Check(WIN32_ERROR error, string what)
    {
        if (error != WIN32_ERROR.ERROR_SUCCESS) throw new InvalidOperationException($"{what}: {error}");
    }
}

/// <summary>Logs lid changes instead of making them.</summary>
sealed class DryLidPolicy(ILidPolicy real) : ILidPolicy
{
    readonly Dictionary<(Guid, bool), LidAction> _written = [];
    public Guid ActiveScheme => real.ActiveScheme;
    public bool IsManagedByPolicy => real.IsManagedByPolicy;
    public bool SchemeExists(Guid scheme) => real.SchemeExists(scheme);
    public LidAction Read(Guid scheme, bool battery) => _written.TryGetValue((scheme, battery), out var a) ? a : real.Read(scheme, battery);
    public void Write(Guid scheme, bool battery, LidAction action)
    {
        _written[(scheme, battery)] = action;
        Log.Write($"dry run: lid action {(battery ? "battery" : "mains")} := {action}");
    }
}

static unsafe class PowerActions
{
    /// <summary>Does what Windows would have done on closing the lid.</summary>
    public static void Perform(LidAction action)
    {
        Log.Write($"performing original lid action: {action}");
        switch (action)
        {
            case LidAction.Sleep: Report("sleep", PInvoke.SetSuspendState(false, false, false)); break;
            case LidAction.Hibernate: Report("hibernate", PInvoke.SetSuspendState(true, false, false)); break;
            case LidAction.Shutdown:
                EnableShutdownPrivilege();
                Report("shutdown", PInvoke.ExitWindowsEx(EXIT_WINDOWS_FLAGS.EWX_SHUTDOWN | EXIT_WINDOWS_FLAGS.EWX_HYBRID_SHUTDOWN, SHUTDOWN_REASON.SHTDN_REASON_FLAG_PLANNED));
                break;
        }
    }

    static void Report(string what, bool ok)
        => Log.Write($"{what}: {(ok ? "ok" : $"failed, error {System.Runtime.InteropServices.Marshal.GetLastSystemError()}")}");

    static void EnableShutdownPrivilege()
    {
        HANDLE token;
        if (!PInvoke.OpenProcessToken(PInvoke.GetCurrentProcess(), TOKEN_ACCESS_MASK.TOKEN_ADJUST_PRIVILEGES | TOKEN_ACCESS_MASK.TOKEN_QUERY, &token)) return;
        var privileges = new TOKEN_PRIVILEGES { PrivilegeCount = 1 };
        fixed (char* name = PInvoke.SE_SHUTDOWN_NAME)
            PInvoke.LookupPrivilegeValue(null, name, &privileges.Privileges.e0.Luid);
        privileges.Privileges.e0.Attributes = TOKEN_PRIVILEGES_ATTRIBUTES.SE_PRIVILEGE_ENABLED;
        PInvoke.AdjustTokenPrivileges(token, false, &privileges, 0, null, null);
        PInvoke.CloseHandle(token);
    }
}

/// <summary>Current power and lid state plus change notifications for a window.</summary>
sealed unsafe class PowerEvents : IDisposable
{
    static readonly Guid[] Settings =
    [
        PInvoke.GUID_LIDSWITCH_STATE_CHANGE, PInvoke.GUID_ACDC_POWER_SOURCE, PInvoke.GUID_BATTERY_PERCENTAGE_REMAINING,
        PInvoke.GUID_ACTIVE_POWERSCHEME, PInvoke.GUID_LIDCLOSE_ACTION,
    ];
    readonly List<HPOWERNOTIFY> _registrations = [];
    readonly HPOWERNOTIFY _suspend;

    public PowerEvents(HWND window)
    {
        foreach (var setting in Settings)
        {
            var id = setting;
            _registrations.Add(PInvoke.RegisterPowerSettingNotification((HANDLE)(nint)window.Value, &id, 0));
        }
        _suspend = PInvoke.RegisterSuspendResumeNotification((HANDLE)(nint)window.Value, 0);
    }

    public static (bool OnBattery, int? Percent) Read()
    {
        SYSTEM_POWER_STATUS s;
        if (!PInvoke.GetSystemPowerStatus(&s)) return (false, null);
        return (s.ACLineStatus == 0, s.BatteryLifePercent <= 100 ? s.BatteryLifePercent : null);
    }

    public void Dispose()
    {
        foreach (var r in _registrations) if (!r.IsNull) PInvoke.UnregisterPowerSettingNotification(r);
        if (!_suspend.IsNull) PInvoke.UnregisterSuspendResumeNotification(_suspend);
    }
}
