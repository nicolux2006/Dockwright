using Dockwright.Core.DockWake;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Power;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Dockwright.Agent.Modules.DockWake;

/// <summary>Locks the session after a time without input. One timer for the remaining time, no polling.</summary>
sealed unsafe class IdleLocker(HWND window, Action locked)
{
    public const nuint Timer = 110;
    const uint DisplayRequired = 2;

    TimeSpan _limit;
    IdleLock? _lock;
    bool _sessionLocked;

    public void Set(int minutes)
    {
        _limit = TimeSpan.FromMinutes(minutes);
        Restart();
    }

    /// <summary>Nothing to do while the session is locked, whoever locked it.</summary>
    public void SessionLocked(bool isLocked)
    {
        _sessionLocked = isLocked;
        Restart();
    }

    void Restart()
    {
        PInvoke.KillTimer(window, Timer);
        _lock = _limit > TimeSpan.Zero && !_sessionLocked ? new(_limit) : null;
        // The time starts now, so turning it on never locks at once.
        if (_lock is not null) Schedule(_limit);
    }

    public void OnTimer()
    {
        PInvoke.KillTimer(window, Timer);
        if (_lock is null) return;
        var now = TimeSpan.FromMilliseconds(Environment.TickCount64);
        if (_lock.Check(now, now - IdleTime(), DisplayInUse()) is { } wait) { Schedule(wait); return; }
        locked();
        // Should locking fail or be a dry run, the next attempt comes after the whole time.
        Schedule(_limit);
    }

    void Schedule(TimeSpan delay) => PInvoke.SetTimer(window, Timer, (uint)Math.Max(1, Math.Ceiling(delay.TotalMilliseconds)), null);

    static TimeSpan IdleTime()
    {
        var info = new LASTINPUTINFO { cbSize = (uint)sizeof(LASTINPUTINFO) };
        return PInvoke.GetLastInputInfo(&info) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.dwTime)) : TimeSpan.Zero;
    }

    /// <summary>Dockwright itself never asks for the display, so this is another program.</summary>
    static bool DisplayInUse()
    {
        uint state;
        return PInvoke.CallNtPowerInformation(POWER_INFORMATION_LEVEL.SystemExecutionState, null, 0, &state, sizeof(uint)) == 0 && (state & DisplayRequired) != 0;
    }
}
