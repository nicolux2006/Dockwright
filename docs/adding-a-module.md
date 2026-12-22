# Adding a module

Modules are compiled in; nothing is loaded at run time.

1. **Logic** goes to `src/Dockwright.Core/<Module>/` without any Win32 calls, with tests in `tests/Dockwright.Core.Tests`.
2. **Settings:** add a section class with `Version` and `Enabled` to `AppSettings`, and repair bad values in `Normalize()`.
3. **Module class** in `src/Dockwright.Agent/Modules/<Module>/` implementing `IModule` (ID, name, status, menu items, start, stop). `Stop` must release every event, handle and process; a disabled module costs nothing. It may be called after a failed `Start`.
4. **Setup:** do nothing but observe while `Settings.SetupDone` is false. The agent starts the module again when the setup is finished.
5. **Threading:** everything runs on the main thread. Use your own `MessageWindow` for Windows messages and timers, and its `Post` to come back from other threads.
6. **Register** it in the module list in `AgentApp` and enable it in `Run`.
7. Texts go to `Strings.cs` in English and German.
8. Respect `IAgentServices.DryRun`: log what would happen instead of doing it.

Exceptions thrown by a module are logged and do not stop the others.
