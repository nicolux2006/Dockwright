namespace Dockwright.Core.DockWake;

public enum ShellStep
{
    Wait,
    /// <summary>Call the restart off, a file operation is running.</summary>
    Busy,
    /// <summary>End the old process the hard way.</summary>
    EndOld,
    StartShell,
    Done,
    Failed,
}

/// <param name="NewShellResponds">Another process owns the taskbar and answers messages.</param>
public readonly record struct ShellSnapshot(bool OldAlive, bool OldHasTaskbar, bool NewShellResponds, bool Copying);

/// <summary>
/// Decides what to do while Explorer restarts, so the user is never left without a taskbar. An old
/// process that has lost its taskbar but does not end freezes every new shell and has to go first.
/// </summary>
public sealed class ShellRestartPolicy
{
    static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(5);
    static readonly TimeSpan LeftoverTimeout = TimeSpan.FromSeconds(1.5);
    static readonly TimeSpan EndRetry = TimeSpan.FromSeconds(2);
    static readonly TimeSpan AutoRestartTime = TimeSpan.FromSeconds(1.5);
    static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(5);
    static readonly TimeSpan SteadyTime = TimeSpan.FromSeconds(1);
    const int MaxEnds = 2, MaxStarts = 3;

    TimeSpan? _taskbarGone, _lastEnd, _lastStart, _responding;
    int _ends, _starts;

    public ShellStep Next(TimeSpan now, ShellSnapshot s)
    {
        if (s.OldAlive && s.OldHasTaskbar)
        {
            if (s.Copying) return ShellStep.Busy;
            return now >= CloseTimeout && EndIsDue(now) ? End(now) : ShellStep.Wait;
        }

        _taskbarGone ??= now;
        _responding = s.NewShellResponds ? _responding ?? now : null;

        if (s.OldAlive)
        {
            if (s.Copying) return _starts == 0 && !s.NewShellResponds ? Start(now) : ShellStep.Wait;
            if (_ends < MaxEnds) return now - _taskbarGone >= LeftoverTimeout && EndIsDue(now) ? End(now) : ShellStep.Wait;
            if (!EndIsDue(now)) return ShellStep.Wait;
        }

        if (s.NewShellResponds) return now - _responding >= SteadyTime ? ShellStep.Done : ShellStep.Wait;
        if (_lastStart is { } started)
        {
            if (now - started < StartTimeout) return ShellStep.Wait;
            return _starts < MaxStarts ? Start(now) : ShellStep.Failed;
        }
        return _lastEnd is { } ended && now - ended < AutoRestartTime ? ShellStep.Wait : Start(now);
    }

    bool EndIsDue(TimeSpan now) => _lastEnd is not { } last || now - last >= EndRetry;

    ShellStep End(TimeSpan now)
    {
        _lastEnd = now;
        _ends++;
        return ShellStep.EndOld;
    }

    ShellStep Start(TimeSpan now)
    {
        _lastStart = now;
        _starts++;
        return ShellStep.StartShell;
    }
}
