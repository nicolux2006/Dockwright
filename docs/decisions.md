# Technical decisions

1. **Pure state machine.** `DockWakeMachine` maps events to effects. It knows no clock and no Win32; timers are effects (`StartTimer`) answered by `TimerElapsed`. The simulator and the real agent run the same logic.
2. **Debounce restarts only when the observed dock state flips**, so unrelated device noise cannot delay an action.
3. **After resume** the dock state is ignored for 3 s, then debounced as usual.
4. **Lid closed, undocked, on battery at start or after resume** runs the short undock delay and then the original action. Otherwise a spurious wake in a bag would keep the laptop running, because the lid action is overridden.
5. **A dock seen while a lid timer runs holds that timer** until the debounce decides. If the dock vanishes again, the short undock delay applies.
6. **Charger plugged in during the grace period:** the grace period continues, then the original action for mains power applies.
7. **Pausing** releases everything (power request, lid values). Resuming adopts the current state like a program start, without an Explorer restart.
8. **Deferred Explorer restarts collapse** into one, however often the dock state changes meanwhile. The power request does not wait for Explorer, because a running copy needs the laptop awake.
9. **Lid values are only restored if they still hold our value** (0). Anything else was set by the user and wins. Limit: a user choosing "do nothing" while it is overridden cannot be told apart from our own value.
10. **Dock match:** at least half of the learned devices must be present. Devices with a real serial number must match it exactly.
11. **Watchdog is the same EXE** with a start parameter. A `RunOnce` entry additionally covers power loss, even without autostart.
12. **Settings UI is self-contained**, so no separate Windows App Runtime installation is needed.
13. **A power request is held during the grace period and the undock delay.** With Modern Standby the closed lid turns the display off, which may let the machine enter standby. It is released before the original lid action runs.
14. **Simulation** drives the real state machine with virtual time and only logs the effects.
15. **`--dry-run`** runs the real detection and state machine but only logs Explorer restarts, lid changes, locking and sleep. The power request is real, it has no lasting effect.
16. **Copy detection** looks for Explorer's progress window, because there is no API for it. Operations too short to show one are not noticed.
17. **Settings types use `set`, not `init`.** The JSON source generator resets missing `init` properties to false or 0, which would switch off options added later.
18. **Tray icon as embedded .ico files**, chosen by taskbar theme and DPI.
19. **Renamed from Traywright to Dockwright** (2026-12-22), because the tool is about docking stations. On the first start settings and learned docks are copied once from `%LOCALAPPDATA%\Traywright`; the old folder stays. Old `Run` and `RunOnce` entries are removed after lid values left behind by a crash are restored. Dockwright does not start while the old version runs. The module keeps its name DockWake.
20. **The watchdog performs the lid action only if the current power source was overridden.** Otherwise Windows already did what the user configured, for example staying on with an external monitor on mains.
21. **The Explorer restart is supervised** (`ShellRestartPolicy`). On the first real test Explorer removed desktop and taskbar but its process never ended. `RmShutdown` blocked for 31 s, and every new shell froze until the leftover process was ended. So the Restart Manager runs on its own thread; a process that lost its taskbar is ended after 1.5 s (unless it copies files), one that ignores the request after 5 s, and the old process always goes before a new shell is started. Folders are reopened only after the new shell has responded for 1 s.
