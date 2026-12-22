using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using Dockwright.Core.Updates;
using Microsoft.Win32;

namespace Dockwright.Agent;

/// <summary>
/// Updates from GitHub releases. Checking and downloading happen in a short-lived second process
/// (--update), so the agent itself never loads any network code.
/// </summary>
static class Updater
{
    public enum Result { UpToDate = 0, Ready = 10, Available = 11, Failed = 12 }

    // The private key is not part of the repository, see docs/releasing.md.
    const string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE8ozpzxY+C4awa4KzDMrYxRpMNu4OqI8Y291JLt3Hy+CgBI5z8aBOJ4lfD+or7Cf93qxzkVO3gG4ePYaukY3p1Q==";
    const string DefaultSource = "https://github.com/nicolux2006/Dockwright/releases/latest/download/";
    public const string ReleasePage = "https://github.com/nicolux2006/Dockwright/releases/latest";

    static readonly TimeSpan ReplaceTimeout = TimeSpan.FromSeconds(30);
    static readonly UpdateVerifier Verifier = new(PublicKey);
    static string Folder => Path.Combine(Log.Folder, "update");
    static string ManifestPath => Path.Combine(Folder, "update.json");
    static string SignaturePath => Path.Combine(Folder, "update.json.sig");
    static string AttemptPath => Path.Combine(Folder, "attempted");
    static string InstallerName => $"Dockwright-Setup-{RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()}.exe";

    public static Version Current => typeof(Updater).Assembly.GetName().Version!;
    /// <summary>Only a copy made by the installer can be updated by it.</summary>
    public static bool IsInstalled { get; } = File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    /// <summary>Installed for all users. Updating then needs an administrator, so it never happens by itself.</summary>
    public static bool ForAllUsers { get; } = IsInstalled && IsMachineInstall();

    static bool IsMachineInstall()
    {
        // Same id as in build/Dockwright.iss.
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{6E0B7C52-3C1F-4C0B-9C55-3B7E5B0D9A41}_is1");
        return key?.GetValue("InstallLocation") is string path && string.Equals(Path.TrimEndingDirectorySeparator(path), Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Entry point of the second process.</summary>
    public static int CheckAndDownload()
    {
        try { return (int)CheckAsync().GetAwaiter().GetResult(); }
        catch (Exception e)
        {
            Log.Write($"update check failed: {e.Message}");
            return (int)Result.Failed;
        }
    }

    static async Task<Result> CheckAsync()
    {
        // Everything downloaded is verified with the key above, so another source can do no harm.
        var source = Environment.GetEnvironmentVariable("DOCKWRIGHT_UPDATE_SOURCE") is { Length: > 0 } s ? s : DefaultSource;
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Dockwright");
        var manifest = await http.GetByteArrayAsync(source + "update.json");
        var signature = await http.GetStringAsync(source + "update.json.sig");
        var file = Verifier.Check(manifest, signature, Current, InstallerName);
        if (file is null)
        {
            if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true);
            return Result.UpToDate;
        }

        Directory.CreateDirectory(Folder);
        if (IsInstalled && !IsValid(file))
        {
            var part = Path.Combine(Folder, InstallerName + ".part");
            using (var response = await http.GetAsync(source + file.Name, HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength is { } length && length != file.Size) throw new InvalidDataException("installer has the wrong size");
                await using var target = File.Create(part);
                await response.Content.CopyToAsync(target);
            }
            bool matches;
            using (var content = File.OpenRead(part)) matches = UpdateVerifier.Matches(content, file);
            if (!matches) { File.Delete(part); throw new InvalidDataException("installer does not match the signed manifest"); }
            File.Move(part, Path.Combine(Folder, InstallerName), overwrite: true);
        }
        await File.WriteAllBytesAsync(ManifestPath, manifest);
        await File.WriteAllTextAsync(SignaturePath, signature);
        return IsInstalled ? Result.Ready : Result.Available;
    }

    static bool IsValid(UpdateFile file)
    {
        var path = Path.Combine(Folder, InstallerName);
        if (!File.Exists(path)) return false;
        using var content = File.OpenRead(path);
        return UpdateVerifier.Matches(content, file);
    }

    /// <summary>Version of a downloaded or announced update that is newer than this program.</summary>
    public static string? PendingVersion()
    {
        try
        {
            if (!File.Exists(ManifestPath)) return null;
            var manifest = File.ReadAllBytes(ManifestPath);
            if (Verifier.Check(manifest, File.ReadAllText(SignaturePath), Current, InstallerName) is null)
            {
                // This is the version we were updated to. The installer that started us may still be running;
                // the next start cleans up then.
                try { Directory.Delete(Folder, recursive: true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                return null;
            }
            return JsonSerializer.Deserialize(manifest, UpdateJson.Default.UpdateManifest)!.Version;
        }
        catch (Exception e) { Log.Write($"stored update is unusable: {e.Message}"); return null; }
    }

    /// <summary>
    /// Checks the downloaded installer once more and starts it; it ends this program and starts the
    /// new version. An automatic attempt happens only once per version.
    /// </summary>
    public static bool Install(string version, bool automatic)
    {
        try
        {
            if (!IsInstalled || (automatic && File.Exists(AttemptPath) && File.ReadAllText(AttemptPath) == version)) return false;
            var file = Verifier.Check(File.ReadAllBytes(ManifestPath), File.ReadAllText(SignaturePath), Current, InstallerName);
            if (file is null || !IsValid(file)) { Log.Write("downloaded installer is missing or damaged"); return false; }
            File.WriteAllText(AttemptPath, version);
            Log.Write($"installing version {version}");
            using var process = Process.Start(new ProcessStartInfo(Path.Combine(Folder, InstallerName), ["/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", ForAllUsers ? "/ALLUSERS" : "/CURRENTUSER"]) { UseShellExecute = false });
            return process is not null;
        }
        catch (Exception e) { Log.Write($"update could not be started: {e.Message}"); return false; }
    }

    /// <summary>
    /// Called by the installer for all users, as the signed-in user: removes the copy installed only
    /// for this user. Settings stay, autostart now points here.
    /// </summary>
    public static int ReplaceUserInstall(string uninstaller)
    {
        try
        {
            var autostart = Autostart.IsEnabled;
            using (var process = Process.Start(new ProcessStartInfo(uninstaller, ["/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART"]) { UseShellExecute = false })) process?.WaitForExit(ReplaceTimeout);
            // The uninstaller continues in a copy of itself and deletes its own file last.
            for (var end = Environment.TickCount64 + (long)ReplaceTimeout.TotalMilliseconds; File.Exists(uninstaller) && Environment.TickCount64 < end;) Thread.Sleep(200);
            if (autostart) Autostart.Set(true);
            Log.Write($"copy for one user replaced, autostart {autostart}");
            return File.Exists(uninstaller) ? 1 : 0;
        }
        catch (Exception e) { Log.Write($"replacing the copy for one user failed: {e.Message}"); return 1; }
    }
}
