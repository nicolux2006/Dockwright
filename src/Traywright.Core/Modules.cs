namespace Traywright.Core;

public sealed record ModuleMenuItem(string Text, Action? Invoke, bool Checked = false);

public interface IModule
{
    string Id { get; }
    string Name { get; }
    string Status { get; }
    IReadOnlyList<ModuleMenuItem> MenuItems { get; }
    void Start();
    void Stop(bool sessionEnding);
}

/// <summary>Starts and stops the compiled-in modules and keeps their failures apart.</summary>
public sealed class ModuleHost(IReadOnlyList<IModule> modules, Action<string> log)
{
    readonly List<IModule> _running = [];

    public IReadOnlyList<IModule> Modules => modules;
    public IReadOnlyList<IModule> Running => _running;

    public void SetEnabled(string id, bool enabled)
    {
        var module = modules.First(m => m.Id == id);
        if (_running.Contains(module) == enabled) return;
        if (enabled)
        {
            if (Guard(module, "start", module.Start)) _running.Add(module);
            else Guard(module, "cleanup", () => module.Stop(false));
        }
        else
        {
            _running.Remove(module);
            Guard(module, "stop", () => module.Stop(false));
        }
    }

    public void StopAll(bool sessionEnding)
    {
        foreach (var module in _running.ToArray())
        {
            _running.Remove(module);
            Guard(module, "stop", () => module.Stop(sessionEnding));
        }
    }

    /// <summary>Runs module code; a failure is logged and does not reach the caller.</summary>
    public bool Guard(IModule module, string what, Action action)
    {
        try { action(); return true; }
        catch (Exception e) { log($"{module.Id}: {what} failed: {e.Message}"); return false; }
    }
}
