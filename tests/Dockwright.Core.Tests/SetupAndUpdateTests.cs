using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dockwright.Core.DockWake;
using Dockwright.Core.Ipc;
using Dockwright.Core.Settings;
using Dockwright.Core.Updates;

namespace Dockwright.Core.Tests;

public sealed class SetupAndUpdateTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("dockwright-test").FullName;
    string File_ => Path.Combine(_dir, "settings.json");
    public void Dispose() => Directory.Delete(_dir, true);

    // --- setup
    [Fact]
    public void First_start_needs_setup() => Assert.False(new SettingsStore(File_).Load().SetupDone);

    [Theory]
    [InlineData("""{"dockWake":{"docks":[{"id":"1","name":"A","devices":[]}]}}""")]
    [InlineData("{ broken")]
    public void Existing_users_do_not_see_the_setup(string file)
    {
        File.WriteAllText(File_, file);
        Assert.True(new SettingsStore(File_).Load().SetupDone);
    }

    [Fact]
    public void Aborted_setup_comes_back()
    {
        var store = new SettingsStore(File_);
        store.Save(store.Load());
        Assert.False(store.Load().SetupDone);
    }

    [Fact]
    public void New_settings_default_to_on()
    {
        File.WriteAllText(File_, "{}");
        var s = new SettingsStore(File_).Load();
        Assert.True(s.AutoUpdate);
        Assert.True(s.DockWake.DetectDocks);
    }

    // --- protocol
    [Fact]
    public void Messages_survive_the_pipe_on_one_line()
    {
        var request = new PipeRequest { Command = PipeCommand.RenameDock, Id = "1", Text = "Büro\n2", Options = new() { GraceMinutes = 9 } };
        var line = JsonSerializer.Serialize(request, PipeJson.Default.PipeRequest);
        Assert.DoesNotContain('\n', line);
        Assert.Equal(request, JsonSerializer.Deserialize(line, PipeJson.Default.PipeRequest));
        var state = new PipeState { Settings = new() { Language = "de" }, Docked = true, Recent = [new(DateTimeOffset.UnixEpoch, "x")] };
        var back = JsonSerializer.Deserialize(JsonSerializer.Serialize(state, PipeJson.Default.PipeState), PipeJson.Default.PipeState)!;
        Assert.Equal(("de", true, "x"), (back.Settings.Language, back.Docked, back.Recent[0].Text));
    }

    // --- updates
    readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    static readonly byte[] Installer = Encoding.UTF8.GetBytes("installer");

    (byte[] Manifest, string Signature) Release(string version = "1.2.0")
    {
        var manifest = JsonSerializer.SerializeToUtf8Bytes(new UpdateManifest(version,
            [new("Dockwright-Setup-x64.exe", Convert.ToHexString(SHA256.HashData(Installer)), Installer.Length)]), UpdateJson.Default.UpdateManifest);
        return (manifest, Convert.ToBase64String(_key.SignData(manifest, HashAlgorithmName.SHA256)));
    }
    UpdateVerifier Verifier => new(Convert.ToBase64String(_key.ExportSubjectPublicKeyInfo()));

    [Fact]
    public void Signed_newer_release_is_accepted()
    {
        var (m, s) = Release();
        var file = Verifier.Check(m, s, new Version(1, 1, 9), "Dockwright-Setup-x64.exe");
        Assert.NotNull(file);
        using var good = new MemoryStream(Installer);
        Assert.True(UpdateVerifier.Matches(good, file));
        using var bad = new MemoryStream(Encoding.UTF8.GetBytes("INSTALLER"));
        Assert.False(UpdateVerifier.Matches(bad, file));
    }

    [Theory]
    [InlineData("1.2.0")]
    [InlineData("1.3.0")]
    public void Same_or_older_release_is_ignored(string current)
    {
        var (m, s) = Release();
        Assert.Null(Verifier.Check(m, s, Version.Parse(current), "Dockwright-Setup-x64.exe"));
    }

    [Fact]
    public void Tampered_or_foreign_manifest_is_rejected()
    {
        var (m, s) = Release();
        var old = new Version(1, 0, 0);
        Assert.Throws<InvalidDataException>(() => Verifier.Check([.. m, (byte)' '], s, old, "x"));
        Assert.Throws<InvalidDataException>(() => Verifier.Check(m, "not base64!", old, "x"));
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.Throws<InvalidDataException>(() => new UpdateVerifier(Convert.ToBase64String(other.ExportSubjectPublicKeyInfo())).Check(m, s, old, "x"));
    }

    [Fact]
    public void Missing_file_for_this_architecture_is_an_error()
    {
        var (m, s) = Release();
        Assert.Throws<InvalidDataException>(() => Verifier.Check(m, s, new Version(1, 0, 0), "Dockwright-Setup-arm64.exe"));
    }

    [Theory]
    [InlineData("1.2")]
    [InlineData("1.2.0-beta")]
    [InlineData("nonsense")]
    public void Odd_versions_in_a_signed_manifest_are_rejected(string version)
    {
        var (m, s) = Release(version);
        Assert.Throws<InvalidDataException>(() => Verifier.Check(m, s, new Version(1, 0, 0), "Dockwright-Setup-x64.exe"));
    }
}
