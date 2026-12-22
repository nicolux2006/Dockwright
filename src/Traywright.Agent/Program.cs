using Traywright.Core.DockWake;
using Traywright.Core.Settings;
using Windows.Win32;
using Windows.Win32.System.Console;

const uint AttachParentProcess = uint.MaxValue;
var dataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Traywright");

if (args is ["--simulate", var target])
{
    // Attaching would replace handles that are already redirected to a file or pipe.
    if (PInvoke.GetStdHandle(STD_HANDLE.STD_OUTPUT_HANDLE).IsNull) PInvoke.AttachConsole(AttachParentProcess);
    var options = new SettingsStore(Path.Combine(dataFolder, "settings.json")).Load().DockWake.Options;
    if (target.Split(':') is ["dockwake", var scenario] && DockWakeSimulator.Run(scenario, options, Console.WriteLine)) return 0;
    Console.Error.WriteLine("Usage: Traywright.exe --simulate dockwake:dock|dockwake:undock");
    return 2;
}

return 0;