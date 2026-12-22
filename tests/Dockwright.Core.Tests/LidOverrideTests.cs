using Dockwright.Core.DockWake;

namespace Dockwright.Core.Tests;

public class LidOverrideTests
{
    sealed class FakePolicy : ILidPolicy
    {
        public Guid Active = Guid.NewGuid();
        public Dictionary<(Guid, bool), LidAction> Values = [];
        public bool Managed;
        public Action? BeforeWrite;
        public FakePolicy() => Add(Active, LidAction.Sleep, LidAction.Hibernate);
        public void Add(Guid g, LidAction ac, LidAction dc) { Values[(g, false)] = ac; Values[(g, true)] = dc; }
        public Guid ActiveScheme => Active;
        public bool IsManagedByPolicy => Managed;
        public bool SchemeExists(Guid s) => Values.ContainsKey((s, true));
        public LidAction Read(Guid s, bool battery) => Values[(s, battery)];
        public void Write(Guid s, bool battery, LidAction a) { BeforeWrite?.Invoke(); Values[(s, battery)] = a; }
    }

    sealed class MemoryStore : ILidBackupStore
    {
        public LidBackup? Saved;
        public LidBackup? Load() => Saved;
        public void Save(LidBackup b) => Saved = b;
        public void Clear() => Saved = null;
    }

    readonly FakePolicy _p = new();
    readonly MemoryStore _s = new();
    LidOverrideManager New() => new(_p, _s);
    LidAction Ac => _p.Values[(_p.Active, false)];
    LidAction Dc => _p.Values[(_p.Active, true)];

    [Fact]
    public void Changes_only_the_requested_values_after_saving_a_backup()
    {
        _p.BeforeWrite = () => Assert.Equal(new LidBackup(_p.Active, null, LidAction.Hibernate), _s.Saved);
        New().Apply(LidScope.Dc);
        Assert.Equal((LidAction.Sleep, LidAction.Nothing), (Ac, Dc));
    }

    [Fact]
    public void Narrowing_and_removing_the_scope_restores_values()
    {
        var m = New();
        m.Apply(LidScope.AcAndDc);
        Assert.Equal((LidAction.Nothing, LidAction.Nothing), (Ac, Dc));
        m.Apply(LidScope.Dc);
        Assert.Equal((LidAction.Sleep, LidAction.Nothing), (Ac, Dc));
        m.Apply(LidScope.None);
        Assert.Equal((LidAction.Sleep, LidAction.Hibernate), (Ac, Dc));
        Assert.Null(_s.Saved);
    }

    [Fact]
    public void Original_is_known_while_overridden_and_when_not()
    {
        var m = New();
        m.Apply(LidScope.Dc);
        Assert.Equal(LidAction.Hibernate, m.Original(onBattery: true));
        Assert.Equal(LidAction.Sleep, m.Original(onBattery: false));
    }

    [Fact]
    public void Plan_switch_restores_the_old_plan_and_takes_over_the_new_one()
    {
        var m = New();
        m.Apply(LidScope.AcAndDc);
        var old = _p.Active;
        _p.Active = Guid.NewGuid();
        _p.Add(_p.Active, LidAction.Shutdown, LidAction.Sleep);
        m.Refresh();
        Assert.Equal(LidAction.Sleep, _p.Values[(old, false)]);
        Assert.Equal(LidAction.Hibernate, _p.Values[(old, true)]);
        Assert.Equal((LidAction.Nothing, LidAction.Nothing), (Ac, Dc));
        Assert.Equal(LidAction.Shutdown, m.Original(onBattery: false));
    }

    [Fact]
    public void User_change_becomes_the_new_original()
    {
        var m = New();
        m.Apply(LidScope.Dc);
        _p.Values[(_p.Active, true)] = LidAction.Shutdown;
        m.Refresh();
        Assert.Equal(LidAction.Nothing, Dc);
        m.Apply(LidScope.None);
        Assert.Equal(LidAction.Shutdown, Dc);
    }

    [Fact]
    public void Restore_does_not_overwrite_a_late_user_change()
    {
        var m = New();
        m.Apply(LidScope.Dc);
        _p.Values[(_p.Active, true)] = LidAction.Shutdown;
        m.Apply(LidScope.None);
        Assert.Equal(LidAction.Shutdown, Dc);
    }

    [Fact]
    public void Recovers_after_a_crash()
    {
        New().Apply(LidScope.AcAndDc);
        Assert.True(New().Recover());
        Assert.Equal((LidAction.Sleep, LidAction.Hibernate), (Ac, Dc));
        Assert.False(New().Recover());
    }

    [Fact]
    public void Recovery_copes_with_a_deleted_plan()
    {
        _s.Saved = new LidBackup(Guid.NewGuid(), LidAction.Sleep, LidAction.Sleep);
        Assert.True(New().Recover());
        Assert.Null(_s.Saved);
    }

    [Fact]
    public void Applying_over_a_leftover_backup_keeps_the_true_original()
    {
        New().Apply(LidScope.Dc);
        var m = New();
        m.Apply(LidScope.Dc);
        Assert.Equal(LidAction.Hibernate, m.Original(true));
    }

    [Fact]
    public void Group_policy_is_respected()
    {
        _p.Managed = true;
        New().Apply(LidScope.AcAndDc);
        Assert.Equal((LidAction.Sleep, LidAction.Hibernate), (Ac, Dc));
        Assert.Null(_s.Saved);
    }

    [Fact]
    public void After_a_crash_only_an_overridden_power_source_needs_the_original_action()
    {
        New().Apply(LidScope.Dc);
        Assert.Equal(LidAction.Hibernate, _s.Saved!.Overridden(onBattery: true));
        // Windows handled the lid itself on mains, so nobody must act now.
        Assert.Null(_s.Saved!.Overridden(onBattery: false));
    }
}
