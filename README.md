<img src="assets/generated/icon-256.png" width="96" alt="">

# Dockwright

A small, fast Windows tool for docking stations. Restarts Explorer and keeps your laptop awake while docked.

No telemetry, no cloud, no administrator rights. The only network access is the daily update check on GitHub, which you can turn off.

<img src="docs/images/setup.png" width="700" alt="First step of the setup: a laptop with and without its dock">

## What it does

| When | What happens |
|---|---|
| Laptop is docked | Explorer restarts, the laptop stays awake, even with the lid closed |
| Laptop is undocked | Explorer restarts, normal Windows power settings apply again |
| Lid closed on battery, not docked | Locks at once and stays on for 3 more minutes so you can dock it |

Every part can be turned off. Docks are detected automatically; if yours is not, you can teach it in the settings.

Dockwright temporarily changes the Windows lid action. The original values are saved first and restored on exit; a small watchdog process restores them if Dockwright crashes.

## Installing

Windows 10 (2004) or later. Download from the [latest release](https://github.com/nicolux2006/Dockwright/releases/latest):

- **`Dockwright-Setup-x64.exe`** (or `arm64`) installs for your user only and updates itself.
- **`Dockwright-Portable-x64.zip`** runs from any folder. It tells you about updates but does not install them.

The files are not signed with a Windows certificate. SmartScreen may therefore warn you; choose **More info → Run anyway**. Updates are checked with Dockwright's own signature before they are installed.

The arm64 version is built automatically but has not been tested on a device yet.

Double-click the icon in the notification area to open the settings, right-click it for the menu. Uninstalling restores the lid action and removes the autostart entry.

<img src="docs/images/docks.png" width="700" alt="Settings page with known docks">
<img src="docs/images/dockwake.png" width="700" alt="Settings page of DockWake">

## Building

Requires the .NET 10 SDK, the Visual Studio C++ build tools (for Native AOT) and, for the installer, Inno Setup 6.

```powershell
dotnet run --project tests/Dockwright.Core.Tests
build/Build-Release.ps1 -Arch x64
```

- `Dockwright.exe --dry-run` detects everything but only logs what it would do (`%LOCALAPPDATA%\Dockwright\dockwright.log`).
- `Dockwright.exe --simulate dockwake:dock` or `dockwake:undock` prints the sequence of actions.
- `build/Test-Agent.ps1` tests the built agent in a dry run with its own data folder.

[Decisions](docs/decisions.md) · [Adding a module](docs/adding-a-module.md) · [Releasing](docs/releasing.md) · [MIT license](LICENSE)

## Contact

[contact@nicolux2006.at](mailto:contact@nicolux2006.at)
