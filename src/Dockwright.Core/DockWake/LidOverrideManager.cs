namespace Dockwright.Core.DockWake;

/// <summary>Values as stored by Windows.</summary>
public enum LidAction { Nothing = 0, Sleep = 1, Hibernate = 2, Shutdown = 3 }

/// <summary>Original values of one power plan. A null value was not changed by us.</summary>
public sealed record LidBackup(Guid Scheme, LidAction? Ac, LidAction? Dc)
{
    /// <summary>The suppressed action, or null if Windows handles the lid itself on this power source.</summary>
    public LidAction? Overridden(bool onBattery) => onBattery ? Dc : Ac;
}

public interface ILidPolicy
{
    Guid ActiveScheme { get; }
    /// <summary>True if a group policy dictates the value.</summary>
    bool IsManagedByPolicy { get; }
    bool SchemeExists(Guid scheme);
    LidAction Read(Guid scheme, bool battery);
    void Write(Guid scheme, bool battery, LidAction action);
}

public interface ILidBackupStore
{
    LidBackup? Load();
    void Save(LidBackup backup);
    void Clear();
}

/// <summary>
/// Temporarily sets the Windows lid action to "do nothing". The originals are on disk before
/// anything is changed, so any process can undo it.
/// </summary>
public sealed class LidOverrideManager(ILidPolicy policy, ILidBackupStore store)
{
    LidScope _scope;
    LidBackup? _backup;

    public void Apply(LidScope scope)
    {
        _scope = policy.IsManagedByPolicy ? LidScope.None : scope;
        _backup ??= store.Load();
        if (_backup is { } old && old.Scheme != policy.ActiveScheme) Restore(keepAc: false, keepDc: false);
        Restore(keepAc: _scope == LidScope.AcAndDc, keepDc: _scope != LidScope.None);
        if (_scope == LidScope.None) return;

        var scheme = policy.ActiveScheme;
        LidAction? ac = _scope == LidScope.AcAndDc ? OriginalOf(scheme, false, _backup?.Ac) : null;
        var dc = OriginalOf(scheme, true, _backup?.Dc);
        var backup = new LidBackup(scheme, ac, dc);
        if (backup != _backup) { store.Save(backup); _backup = backup; }
        if (ac is not null) Override(scheme, false);
        Override(scheme, true);
    }

    /// <summary>Call when the active plan or a lid value changed: takes both over as the new original.</summary>
    public void Refresh() => Apply(_scope);

    /// <summary>Undoes changes left behind by a crashed process. Returns whether there were any.</summary>
    public bool Recover()
    {
        _backup = store.Load();
        if (_backup is null) return false;
        Restore(keepAc: false, keepDc: false);
        return true;
    }

    /// <summary>What Windows would do on lid close without us.</summary>
    public LidAction Original(bool onBattery)
        => (onBattery ? _backup?.Dc : _backup?.Ac) ?? policy.Read(policy.ActiveScheme, onBattery);

    LidAction OriginalOf(Guid scheme, bool battery, LidAction? known)
    {
        var current = policy.Read(scheme, battery);
        return current == LidAction.Nothing && known is { } k ? k : current;
    }

    void Override(Guid scheme, bool battery)
    {
        if (policy.Read(scheme, battery) != LidAction.Nothing) policy.Write(scheme, battery, LidAction.Nothing);
    }

    void Restore(bool keepAc, bool keepDc)
    {
        if (_backup is not { } b) return;
        if (policy.SchemeExists(b.Scheme))
        {
            if (!keepAc) RestoreValue(b.Scheme, false, b.Ac);
            if (!keepDc) RestoreValue(b.Scheme, true, b.Dc);
        }
        var rest = new LidBackup(b.Scheme, keepAc ? b.Ac : null, keepDc ? b.Dc : null);
        if (rest is { Ac: null, Dc: null }) { store.Clear(); _backup = null; }
        else if (rest != b) { store.Save(rest); _backup = rest; }
    }

    // A value that is no longer ours was set by the user and wins.
    void RestoreValue(Guid scheme, bool battery, LidAction? original)
    {
        if (original is { } o && o != LidAction.Nothing && policy.Read(scheme, battery) == LidAction.Nothing)
            policy.Write(scheme, battery, o);
    }
}
