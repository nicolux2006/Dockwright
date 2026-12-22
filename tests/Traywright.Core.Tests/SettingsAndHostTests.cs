using System.Text.Json;
using Traywright.Core;
using Traywright.Core.DockWake;
using Traywright.Core.Settings;

namespace Traywright.Core.Tests;

public sealed class SettingsAndHostTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("traywright-test").FullName;
    string File_ => Path.Combine(_dir, "settings.json");
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void Missing_file_gives_defaults()
    {
        var s = new SettingsStore(File_).Load();
        Assert.True(s.DockWake.Enabled);
        Assert.Equal(new DockWakeOptions(), s.DockWake.Options);
    }

    [Fact]
    public void Round_trips_and_leaves_no_temp_files()
    {
        var store = new SettingsStore(File_);
        var s = new AppSettings { Language = "de" };
        s.DockWake.Options = new() { GraceMinutes = 7 };
        s.DockWake.Docks.Add(new() { Id = "1", Name = "Büro", Devices = [new("USB", "VID_1&PID_2", "S", "Hub")] });
        store.Save(s);
        store.Save(s);
        var r = store.Load();
        Assert.Equal(("de", 7, "Büro", "S"), (r.Language, r.DockWake.Options.GraceMinutes, r.DockWake.Docks[0].Name, r.DockWake.Docks[0].Devices[0].Serial));
        Assert.Equal(1, r.DockWake.Version);
        Assert.Single(Directory.GetFiles(_dir));
    }

    [Theory]
    [InlineData("{ \"dockWake\": {")]
    [InlineData("null")]
    [InlineData("")]
    public void Broken_file_gives_defaults_and_is_kept_aside(string text)
    {
        File.WriteAllText(File_, text);
        Assert.Equal(3, new SettingsStore(File_).Load().DockWake.Options.GraceMinutes);
        Assert.Equal(text, File.ReadAllText(File_ + ".broken"));
    }

    [Fact]
    public void Null_sections_and_out_of_range_values_are_repaired()
    {
        File.WriteAllText(File_, """{"dockWake":{"options":{"graceMinutes":99,"undockDelaySeconds":-5,"debounceSeconds":0},"docks":null}}""");
        var d = new SettingsStore(File_).Load().DockWake;
        Assert.Equal((15, 0, 1), (d.Options.GraceMinutes, d.Options.UndockDelaySeconds, d.Options.DebounceSeconds));
        Assert.Empty(d.Docks);
    }

    [Fact]
    public void Options_missing_in_an_older_file_get_their_defaults()
    {
        File.WriteAllText(File_, """{"dockWake":{"options":{"graceMinutes":5},"docks":[{"id":"1","name":"A","devices":[]}]}}""");
        var d = new SettingsStore(File_).Load().DockWake;
        Assert.Equal(new DockWakeOptions { GraceMinutes = 5 }, d.Options);
        Assert.True(d.Docks[0].Enabled);
    }

    [Fact]
    public void Lid_backup_survives_and_broken_backup_is_ignored()
    {
        var path = Path.Combine(_dir, "lid.json");
        var store = new LidBackupFile(path);
        Assert.Null(store.Load());
        var b = new LidBackup(Guid.NewGuid(), LidAction.Sleep, null);
        store.Save(b);
        Assert.Equal(b, store.Load());
        File.WriteAllText(path, "{");
        Assert.Null(store.Load());
        store.Clear();
        Assert.False(File.Exists(path));
    }

    sealed class FakeModule(string id, bool fail = false) : IModule
    {
        public bool Running;
        public string Id => id;
        public string Name => id;
        public string Status => "";
        public IReadOnlyList<ModuleMenuItem> MenuItems => fail ? throw new InvalidOperationException("menu") : [];
        public void Start() { if (fail) throw new InvalidOperationException("boom"); Running = true; }
        public void Stop(bool sessionEnding) { Running = false; if (fail) throw new InvalidOperationException("stop"); }
    }

    [Fact]
    public void A_failing_module_does_not_affect_others()
    {
        var log = new List<string>();
        FakeModule bad = new("bad", true), good = new("good");
        var host = new ModuleHost([bad, good], log.Add);
        host.SetEnabled("bad", true);
        host.SetEnabled("good", true);
        Assert.True(good.Running);
        Assert.Equal(["good"], host.Running.Select(m => m.Id));
        Assert.Contains(log, l => l.Contains("bad") && l.Contains("boom"));
    }

    [Fact]
    public void Disabling_stops_and_enabling_twice_starts_once()
    {
        var m = new FakeModule("m");
        var host = new ModuleHost([m], _ => { });
        host.SetEnabled("m", true);
        host.SetEnabled("m", true);
        host.SetEnabled("m", false);
        Assert.False(m.Running);
        host.SetEnabled("m", true);
        host.StopAll(sessionEnding: true);
        Assert.Empty(host.Running);
    }
}
