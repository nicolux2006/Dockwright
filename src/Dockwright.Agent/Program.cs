using Dockwright.Core;
using Dockwright.Agent;
using Dockwright.Agent.Modules.DockWake;
using Dockwright.Core.DockWake;
using Dockwright.Core.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;
using Windows.Win32.System.Console;

AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write($"fatal: {e.ExceptionObject}");

switch (args)
{
    case ["--simulate", var target]: return Simulate(target);
    case ["--watchdog", var pid] when uint.TryParse(pid, out var agentPid): return Watchdog.Run(agentPid);
    case ["--update"]: return Updater.CheckAndDownload();
    case ["--quit"]: return RunningAgent.Quit();
    case ["--quit", "--all-users"]: return RunningAgent.Quit(allUsers: true);
    case ["--replace", var uninstaller]: return Updater.ReplaceUserInstall(uninstaller);
    case ["--uninstall"]:
        RunningAgent.Quit();
        Autostart.Set(false);
        return Watchdog.Recover(performLidAction: false);
}

// Installed by a management tool: services have no taskbar.
using (var self = System.Diagnostics.Process.GetCurrentProcess()) if (self.SessionId == 0) return 5;

using var single = new Mutex(false, @"Local\Dockwright" + InstanceName.Suffix);
var free = false;
try { free = single.WaitOne(0); }
catch (AbandonedMutexException) { free = true; }
// A running agent looks after the lid values itself.
if (!free)
{
    // Starting the program again opens its settings.
    if (args is [] or ["--settings"]) RunningAgent.OpenSettings();
    return 0;
}
if (args is ["--recover"]) return Watchdog.Recover(performLidAction: false);
if (IsElevated()) { Log.Write(Strings.Elevated); return 3; }

if (LegacyVersion.IsRunning()) { Log.Write("the old version is still running, exiting"); return 4; }

var dryRun = args.Contains("--dry-run");
LegacyVersion.TakeOver(dryRun);
new AgentApp(dryRun).Run(openSettings: args.Contains("--settings"));
return 0;

static int Simulate(string target)
{
    const uint AttachParentProcess = uint.MaxValue;
    // Attaching would replace handles that are already redirected to a file or pipe.
    if (PInvoke.GetStdHandle(STD_HANDLE.STD_OUTPUT_HANDLE).IsNull) PInvoke.AttachConsole(AttachParentProcess);
    var options = new SettingsStore(Path.Combine(Log.Folder, "settings.json")).Load().DockWake.Options;
    if (target.Split(':') is ["dockwake", var scenario] && DockWakeSimulator.Run(scenario, options, Console.WriteLine)) return 0;
    Console.Error.WriteLine("Usage: Dockwright.exe --simulate dockwake:dock|dockwake:undock");
    return 2;
}

// An elevated agent would start an elevated Explorer. With UAC turned off there is no other kind of
// process, so only an explicitly elevated token counts.
static unsafe bool IsElevated()
{
    HANDLE token;
    if (!PInvoke.OpenProcessToken(PInvoke.GetCurrentProcess(), TOKEN_ACCESS_MASK.TOKEN_QUERY, &token)) return false;
    TOKEN_ELEVATION_TYPE type;
    uint size;
    var ok = PInvoke.GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenElevationType, &type, sizeof(TOKEN_ELEVATION_TYPE), &size);
    PInvoke.CloseHandle(token);
    return ok && type == TOKEN_ELEVATION_TYPE.TokenElevationTypeFull;
}
