using Dockwright.Core.DockWake;
using Dockwright.Core.Settings;

namespace Dockwright.Core.Tests;

public class TimeoutOverrideTests
{
    sealed class Fake : ITimeoutPolicy, ITimeoutBackupStore
    {
        public Guid Active = Guid.NewGuid();
        public Dictionary<(Guid, PowerTimeout, bool), uint> Values = [];
        public TimeoutBackup? Saved;
        public HashSet<PowerTimeout> Managed = [];
        public int FailAfter = int.MaxValue, Writes;
        public Fake() => Add(Active);
        public void Add(Guid g)
        {
            foreach (var battery in new[] { false, true })
                (Values[(g, PowerTimeout.Display, battery)], Values[(g, PowerTimeout.LockedDisplay, battery)], Values[(g, PowerTimeout.Sleep, battery)]) = (300, 30, 300);
        }
        public Guid ActiveScheme => Active;
        public bool SchemeExists(Guid s) => Values.ContainsKey((s, PowerTimeout.Display, false));
        public bool IsManaged(PowerTimeout s) => Managed.Contains(s);
        public uint Read(Guid s, PowerTimeout t, bool b) => Values[(s, t, b)];
        public void Write(Guid s, PowerTimeout t, bool b, uint v)
        {
            if (Writes++ >= FailAfter) throw new InvalidOperationException("crash");
            Assert.NotNull(Saved);
            Values[(s, t, b)] = v;
        }
        public TimeoutBackup? Load() => Saved;
        public void Save(TimeoutBackup b) => Saved = b;
        public void Clear() => Saved = null;
    }

    readonly Fake _f = new();
    TimeoutOverrideManager New() => new(_f, _f);
    (uint, uint, uint) Now(bool battery = false) => (_f.Values[(_f.Active, PowerTimeout.Display, battery)], _f.Values[(_f.Active, PowerTimeout.LockedDisplay, battery)], _f.Values[(_f.Active, PowerTimeout.Sleep, battery)]);

    [Fact]
    public void Display_never_also_covers_the_lock_screen()
    {
        New().Apply(0, null);
        Assert.Equal((0u, 0u, 300u), Now());
        Assert.Equal((0u, 0u, 300u), Now(battery: true));
    }

    [Fact]
    public void Everything_is_restored()
    {
        var m = New();
        m.Apply(10, 30);
        Assert.Equal((600u, 600u, 1800u), Now());
        m.Apply(null, 30);
        Assert.Equal((300u, 30u, 1800u), Now());
        m.Apply(null, null);
        Assert.Equal((300u, 30u, 300u), Now());
        Assert.Null(_f.Saved);
    }

    [Fact]
    public void Change_by_the_user_becomes_the_new_original()
    {
        var m = New();
        m.Apply(0, null);
        _f.Values[(_f.Active, PowerTimeout.Display, false)] = 900;
        m.Refresh();
        Assert.Equal(0u, Now().Item1);
        m.Apply(null, null);
        Assert.Equal(900u, Now().Item1);
    }

    [Fact]
    public void Own_change_reported_by_windows_does_not_write_again()
    {
        var m = New();
        m.Apply(0, 30);
        var writes = _f.Writes;
        m.Refresh();
        Assert.Equal(writes, _f.Writes);
    }

    [Fact]
    public void Plan_switch_moves_the_change_to_the_new_plan()
    {
        var m = New();
        m.Apply(0, null);
        var old = _f.Active;
        _f.Add(_f.Active = Guid.NewGuid());
        m.Refresh();
        Assert.Equal(300u, _f.Values[(old, PowerTimeout.Display, false)]);
        Assert.Equal((0u, 0u, 300u), Now());
    }

    [Fact]
    public void A_crash_at_any_write_can_be_undone()
    {
        for (var crash = 0; crash < 16; crash++)
        {
            var f = new Fake { FailAfter = crash };
            var m = new TimeoutOverrideManager(f, f);
            try { m.Apply(10, 30); m.Apply(0, 60); }
            catch (InvalidOperationException) { }
            f.FailAfter = int.MaxValue;
            new TimeoutOverrideManager(f, f).Recover();
            foreach (var ((_, setting, _), value) in f.Values) Assert.Equal(setting == PowerTimeout.LockedDisplay ? 30u : 300u, value);
            Assert.Null(f.Saved);
        }
    }

    [Fact]
    public void Group_policy_is_respected()
    {
        _f.Managed.Add(PowerTimeout.Display);
        New().Apply(0, 30);
        Assert.Equal((300u, 0u, 1800u), Now());
    }

    [Fact]
    public void Deleted_plan_does_not_block_recovery()
    {
        New().Apply(0, null);
        _f.Values.Clear();
        Assert.True(New().Recover());
        Assert.Null(_f.Saved);
    }

    [Fact]
    public void Backup_file_round_trip()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("dockwright-test").FullName, "b.json");
        var store = new TimeoutBackupFile(path);
        Assert.Null(store.Load());
        var b = new TimeoutBackup(Guid.NewGuid(), [new(PowerTimeout.LockedDisplay, true, 30, 0)]);
        store.Save(b);
        Assert.Equal(b.Changes, store.Load()!.Changes);
        File.WriteAllText(path, "{}");
        Assert.Null(store.Load());
        Directory.Delete(Path.GetDirectoryName(path)!, true);
    }

    [Fact]
    public void Options_keep_null_and_zero_apart()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("dockwright-test").FullName, "s.json");
        var store = new SettingsStore(path);
        var s = store.Load();
        Assert.Equal((null, 0, 0), (s.DockWake.Options.DockDisplayMinutes, s.DockWake.Options.DockSleepMinutes, s.DockWake.Options.DockLockMinutes));
        s.DockWake.Options = new() { DockDisplayMinutes = 0, DockSleepMinutes = null, DockLockMinutes = -5 };
        store.Save(s);
        var o = store.Load().DockWake.Options;
        Assert.Equal((0, null, 0), (o.DockDisplayMinutes, o.DockSleepMinutes, o.DockLockMinutes));
        Directory.Delete(Path.GetDirectoryName(path)!, true);
    }
}

public class IdleLockTests
{
    static TimeSpan M(double minutes) => TimeSpan.FromMinutes(minutes);
    readonly IdleLock _lock = new(M(10));

    [Fact]
    public void Locks_only_after_the_whole_time_without_input()
    {
        Assert.Equal(M(10), _lock.Check(M(100), M(100), false));
        Assert.Equal(M(4), _lock.Check(M(110), M(104), false));
        Assert.Null(_lock.Check(M(114), M(104), false));
    }

    [Fact]
    public void A_video_counts_as_use()
    {
        Assert.Equal(M(10), _lock.Check(M(110), M(100), true));
        Assert.Null(_lock.Check(M(120), M(100), false));
    }

    [Fact]
    public void Input_after_a_video_counts_again()
    {
        _lock.Check(M(110), M(100), true);
        Assert.Equal(M(5), _lock.Check(M(120), M(115), false));
    }
}
