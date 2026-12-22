using Traywright.Agent;
using Traywright.Agent.Modules.DockWake;
using Traywright.Core.DockWake;
using Traywright.Core.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;
using Windows.Win32.System.Console;

AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write($"fatal: {e.ExceptionObject}");

switch (args)
{
    case ["--simulate", var target]: return Simulate(target);
    case ["--watchdog", var pid] when uint.TryParse(pid, out var agentPid): return Watchdog.Run(agentPid);
}

using var single = new Mutex(false, @"Local\Traywright");
var free = false;
try { free = single.WaitOne(0); }
catch (AbandonedMutexException) { free = true; }
// A running agent looks after the lid values itself.
if (!free) return 0;
if (args is ["--recover"]) return Watchdog.Recover(performLidAction: false);
if (IsElevated()) { Log.Write(Strings.Elevated); return 3; }

new AgentApp(dryRun: args.Contains("--dry-run")).Run();
return 0;

static int Simulate(string target)
{
    const uint AttachParentProcess = uint.MaxValue;
    // Attaching would replace handles that are already redirected to a file or pipe.
    if (PInvoke.GetStdHandle(STD_HANDLE.STD_OUTPUT_HANDLE).IsNull) PInvoke.AttachConsole(AttachParentProcess);
    var options = new SettingsStore(Path.Combine(Log.Folder, "settings.json")).Load().DockWake.Options;
    if (target.Split(':') is ["dockwake", var scenario] && DockWakeSimulator.Run(scenario, options, Console.WriteLine)) return 0;
    Console.Error.WriteLine("Usage: Traywright.exe --simulate dockwake:dock|dockwake:undock");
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
