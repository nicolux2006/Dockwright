<img src="assets/generated/icon-256.png" width="96" alt="">

# Dockwright

A small, fast Windows tool for docking stations. Restarts Explorer and keeps your laptop awake while docked.

**Why restart Explorer?** Laptop and monitor often use different scaling, for example 200 % and 100 %. After switching between them, Explorer tends to show blurry icons and folder columns that are far too wide. A restart fixes that, and Dockwright does it for you.

No telemetry, no cloud, no administrator rights needed. The only network access is the daily update check on GitHub, which you can turn off.

<img src="docs/images/setup.png" width="700" alt="First step of the setup: a laptop with and without its dock">

## What it does

| When | What happens |
|---|---|
| Laptop is docked | Explorer restarts, the laptop stays awake, even with the lid closed |
| Laptop is undocked | Explorer restarts, normal Windows power settings apply again |
| Lid closed on battery, not docked | Locks at once and stays on for 3 more minutes so you can dock it |

At the dock you can also choose when the screen turns off, when the laptop may sleep and after how long without use it locks. For example: never turn off, never sleep, but lock after 15 minutes.

Every part can be turned off. Docks are detected automatically; if yours is not, you can teach it in the settings.

Dockwright temporarily changes the Windows lid action and, if you choose times for the dock, the screen and sleep timeouts. The original values are saved first and restored on exit; a small watchdog process restores them if Dockwright crashes.

## Installing

Windows 10 (2004) or later. Download from the [latest release](https://github.com/nicolux2006/Dockwright/releases/latest):

- **`Dockwright-Setup-x64.exe`** (or `arm64`) asks how you want to use it:
  - **Only for me:** no administrator rights, updates install by themselves.
  - **For all users:** needs administrator rights, also for each update.
  - **Portable:** only copies the program into a folder.
- **`Dockwright-Portable-x64.zip`** is the portable copy without an installer. Portable copies tell you about updates but do not install them.

For unattended installation use `/VERYSILENT` with `/CURRENTUSER`, `/ALLUSERS` or `/PORTABLE=1 /DIR="C:\Folder"`.

The files are not signed with a Windows certificate. SmartScreen may therefore warn you; choose **More info → Run anyway**. Updates are checked with Dockwright's own signature before they are installed.

The arm64 version is built automatically but has not been tested on a device yet.

Double-click the icon in the notification area to open the settings, right-click it for the menu. The settings window and the menu can be light, dark or follow Windows. Uninstalling restores the power settings and removes the autostart entry.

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
