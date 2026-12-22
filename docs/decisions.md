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
22. **Docks are detected by structure** (`DockDetector`). External trees are found through the removal policy and merged when their hubs share a container, because the USB 2 and USB 3 halves hang on different controllers. Points: network 2; built-in audio, DisplayLink, a control device named "dock" and USB4/Thunderbolt 3 each; monitor controls 1; known dock vendor 1 (only on top of other evidence). From 5 points with network or DisplayLink a dock is certain; a monitor additionally needs a device named "dock". Less is uncertain, no points means no dock. Devices plugged into the dock (webcam, headset, mouse) are left out through their container.
23. **USB4 routers count by position, not by the removable flag.** Windows reports the router of an attached dock as built in. Everything below `USB4\VID_…` is external, the host router is `ROOT_DEVICE_ROUTER`.
24. **Detection runs once per new device.** Known docks are matched by id at once. Only when an id shows up that was never analyzed, the tree is read after 2 s of quiet. A new certain dock then takes the normal docking path, so it triggers once.
25. **Editing the dock list is not docking.** Confirming, rejecting or teaching a dock adopts the state without an Explorer restart (`DockListChanged`).
26. **Before the setup is finished the state machine is never started.** Every effect comes out of it, so nothing can happen; only detection and display run. A missing settings file means first start; files without `setupDone` belong to existing users.
27. **The settings window holds no state.** It shows what the agent sends over the pipe and sends requests back. The pipe exists only while the window is open or opening and is limited to the current user. The window closes with the agent.
28. **Updates are signed with our own key** (ECDSA P-256), because the files have no Windows signature. `update.json` contains version and hashes; only newer versions are accepted. See [releasing](releasing.md).
29. **Update checks run in a short-lived second process**, so the agent never loads network code. A downloaded update is installed at the next program start, before anything else runs, or from the menu. One automatic attempt per version. Portable copies are only told about it.
30. **The installer never uses the Restart Manager.** It asks Dockwright to exit (`--quit`), which restores the lid values first.
31. **Tray:** double-click or Enter opens the settings, right-click the menu. A single left click does nothing, otherwise a menu would get in the way of the double-click.
