using Dockwright.Core.Settings;

namespace Dockwright.Core.Tests;

public sealed class LegacySettingsTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory("dockwright-test").FullName;
    string Old => Path.Combine(_root, "old");
    string New => Path.Combine(_root, "new");
    public void Dispose() => Directory.Delete(_root, true);

    void WriteOld(string text)
    {
        Directory.CreateDirectory(Old);
        File.WriteAllText(Path.Combine(Old, "settings.json"), text);
    }

    [Fact]
    public void Copies_settings_once_and_keeps_the_old_file()
    {
        WriteOld("""{"language":"de","dockWake":{"docks":[{"id":"1","name":"Office","devices":[]}]}}""");
        Assert.True(LegacySettings.Import(Old, New));
        Assert.Equal("Office", new SettingsStore(Path.Combine(New, "settings.json")).Load().DockWake.Docks[0].Name);
        Assert.True(File.Exists(Path.Combine(Old, "settings.json")));
        Assert.False(LegacySettings.Import(Old, New));
    }

    [Fact]
    public void Never_overwrites_existing_settings()
    {
        WriteOld("old");
        Directory.CreateDirectory(New);
        File.WriteAllText(Path.Combine(New, "settings.json"), "new");
        Assert.False(LegacySettings.Import(Old, New));
        Assert.Equal("new", File.ReadAllText(Path.Combine(New, "settings.json")));
    }

    [Fact]
    public void Does_nothing_without_old_settings() => Assert.False(LegacySettings.Import(Old, New));
}
