<img src="assets/generated/icon-256.png" width="96" alt="">

# Dockwright

A small, fast Windows tool for docking stations. Restarts Explorer and keeps your laptop awake while docked.

Everything runs locally: no telemetry, no cloud, no administrator rights.

**Status:** early development. The settings window and the installer do not exist yet.

## DockWake

| When | What happens |
|---|---|
| Laptop is docked | Explorer restarts, the laptop stays awake, even with the lid closed |
| Laptop is undocked | Explorer restarts, normal Windows power settings apply again |
| Lid closed on battery, not docked | Locks at once and stays on for 3 more minutes so you can dock it |

DockWake temporarily changes the Windows lid action. The original values are saved first and restored on exit; a small watchdog process restores them if Dockwright crashes.

## Building

Requires the .NET 10 SDK and the Visual Studio C++ build tools (for Native AOT).

```powershell
dotnet run --project tests/Dockwright.Core.Tests
dotnet publish src/Dockwright.Agent -c Release -r win-x64 -o artifacts/x64
```

- `Dockwright.exe --dry-run` detects everything but only logs what it would do (`%LOCALAPPDATA%\Dockwright\dockwright.log`).
- `Dockwright.exe --simulate dockwake:dock` or `dockwake:undock` prints the sequence of actions.

[Decisions](docs/decisions.md) · [Adding a module](docs/adding-a-module.md) · [MIT license](LICENSE)

## Contact

[contact@nicolux2006.at](mailto:contact@nicolux2006.at)
