# Dockwright Implementation Plan

**Goal:** A small, fast Windows tool for docking stations: a tray agent whose first module, DockWake, reacts to docking.

**Architecture:** `Dockwright.Core` holds pure logic (state machine, lid backup, dock matching, settings). `Dockwright.Agent` is a Native AOT Win32 process executing effects. `Dockwright.Settings` is a short-lived WinUI 3 process talking over a per-user named pipe.

**Constraints:** no telemetry, no admin rights, no polling. Agent plus watchdog < 15 MB private working set, tray icon < 300 ms, action < 200 ms after stable state, settings window < 1 s. Decisions: `docs/decisions.md`. Tests that restart Explorer, sleep the machine or change the lid action need the owner's consent each time.

- [x] **1 Core:** settings store, module host, state machine, lid override manager, dock learning and matching, `--simulate`.
- [ ] **2 Agent:** S0 spikes; device notifications; Explorer restart (Restart Manager, folder windows, busy detection, taskbar check); power requests; lid values; watchdog; tray; icon; release `v0.1.0`.
- [x] **3 Settings UI:** pipe protocol, pages, learning wizard, accessibility and scaling checks.
- [x] **4 Delivery** (the release itself waits for the tests on the real dock): Inno Setup, portable ZIPs x64/arm64, CI and release workflows, README.

## Review focus
- Undock while the lid is closed and Explorer is copying: the lid action still happens on time.
- Resume in a bag with the lid closed: goes back to sleep.
- Corrupt or half-written settings or backup file: defaults are used, the file is kept aside.
- Power plan deleted while overridden: recovery does not loop or crash.
- Two docks of the same model without serial numbers: treated as the same dock.
