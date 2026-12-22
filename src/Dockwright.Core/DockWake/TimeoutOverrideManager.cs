namespace Dockwright.Core.DockWake;

public enum PowerTimeout
{
    Display,
    /// <summary>Display off on the lock screen; a separate, normally hidden setting of 60 s or less.</summary>
    LockedDisplay,
    Sleep,
}

/// <summary>One changed value. Seconds, 0 is never.</summary>
public sealed record TimeoutChange(PowerTimeout Setting, bool Battery, uint Original, uint Written);

public sealed record TimeoutBackup(Guid Scheme, List<TimeoutChange> Changes);

public interface ITimeoutPolicy
{
    Guid ActiveScheme { get; }
    bool SchemeExists(Guid scheme);
    /// <summary>True if a group policy dictates the value.</summary>
    bool IsManaged(PowerTimeout setting);
    uint Read(Guid scheme, PowerTimeout setting, bool battery);
    void Write(Guid scheme, PowerTimeout setting, bool battery, uint seconds);
}

public interface ITimeoutBackupStore
{
    TimeoutBackup? Load();
    void Save(TimeoutBackup backup);
    void Clear();
}

/// <summary>
/// Temporarily replaces the Windows timeouts, so Windows itself measures the idle time and keeps
/// respecting videos and presentations. As with the lid, the originals are on disk before anything
/// is changed, and a value that is no longer ours belongs to the user.
/// </summary>
public sealed class TimeoutOverrideManager(ITimeoutPolicy policy, ITimeoutBackupStore store)
{
    static readonly bool[] PowerSources = [false, true];
    Dictionary<PowerTimeout, uint> _wanted = [];
    TimeoutBackup? _backup;

    /// <summary>Minutes; null leaves the Windows setting alone, 0 is never.</summary>
    public void Apply(int? displayMinutes, int? sleepMinutes)
    {
        _wanted = [];
        if (displayMinutes is { } d) _wanted[PowerTimeout.Display] = _wanted[PowerTimeout.LockedDisplay] = (uint)d * 60;
        if (sleepMinutes is { } s) _wanted[PowerTimeout.Sleep] = (uint)s * 60;
        Refresh();
    }

    /// <summary>Call when the active plan or a timeout changed: takes both over as the new original.</summary>
    public void Refresh()
    {
        _backup ??= store.Load();
        var scheme = policy.ActiveScheme;
        // First back to the originals wherever our value is no longer wanted; a crash at any point can be undone.
        Restore(c => _backup!.Scheme == scheme && _wanted.TryGetValue(c.Setting, out var w) && w == c.Written);

        var changes = new List<TimeoutChange>();
        foreach (var (setting, wanted) in _wanted)
        {
            if (policy.IsManaged(setting)) continue;
            foreach (var battery in PowerSources)
            {
                var current = policy.Read(scheme, setting, battery);
                var known = _backup?.Changes.Find(c => c.Setting == setting && c.Battery == battery);
                var original = known is not null && current == known.Written ? known.Original : current;
                if (original != wanted) changes.Add(new(setting, battery, original, wanted));
            }
        }
        Save(changes.Count == 0 ? null : new(scheme, changes));
        foreach (var c in changes)
            if (policy.Read(scheme, c.Setting, c.Battery) != c.Written) policy.Write(scheme, c.Setting, c.Battery, c.Written);
    }

    /// <summary>Undoes changes left behind by a crashed process. Returns whether there were any.</summary>
    public bool Recover()
    {
        _backup = store.Load();
        if (_backup is null) return false;
        Restore(_ => false);
        return true;
    }

    void Restore(Predicate<TimeoutChange> keep)
    {
        if (_backup is not { } b) return;
        var exists = policy.SchemeExists(b.Scheme);
        foreach (var c in b.Changes)
            if (!keep(c) && exists && policy.Read(b.Scheme, c.Setting, c.Battery) == c.Written) policy.Write(b.Scheme, c.Setting, c.Battery, c.Original);
        var rest = b.Changes.FindAll(keep);
        Save(rest.Count == 0 ? null : new(b.Scheme, rest));
    }

    void Save(TimeoutBackup? backup)
    {
        if (backup is null)
        {
            if (_backup is not null) store.Clear();
        }
        else if (_backup is null || _backup.Scheme != backup.Scheme || !_backup.Changes.SequenceEqual(backup.Changes)) store.Save(backup);
        _backup = backup;
    }
}
