using Dockwright.Agent.Shell;
using Dockwright.Core.DockWake;
using Dockwright.Core.Ipc;
using Dockwright.Core.Settings;
using Windows.Win32;

namespace Dockwright.Agent.Modules.DockWake;

/// <summary>
/// Knows which dock is attached. Known docks are matched by id at once; only devices never seen
/// before are analyzed, after they have settled. Also runs the learning wizard.
/// </summary>
/// <param name="observeOnly">During the first setup: find docks but do not store them.</param>
sealed unsafe class DockTracker(IAgentServices agent, MessageWindow window, bool observeOnly) : IDisposable
{
    const nuint AnalyzeTimer = 100, LearnTimer = 101;
    static readonly TimeSpan AnalyzeSettleTime = TimeSpan.FromSeconds(2), LearnSettleTime = TimeSpan.FromSeconds(6);

    readonly HashSet<string> _analyzed = new(StringComparer.OrdinalIgnoreCase);
    DeviceWatcher? _watcher;
    List<DeviceInfo>? _undocked;
    int _eventPending;
    bool _disposed;

    /// <summary>A known dock came or went.</summary>
    public event Action? Observed;
    /// <summary>The list of docks was edited.</summary>
    public event Action? ListChanged;

    public DockProfile? Current { get; private set; }
    /// <summary>Attached and not stored yet; only while observing.</summary>
    public DockFinding? Finding { get; private set; }
    public LearnPhase Learn { get; private set; }
    public List<DockCandidate> Candidates { get; private set; } = [];

    DockWakeSettings Settings => agent.Settings.DockWake;

    public void Start()
    {
        _watcher = new DeviceWatcher(OnDevicesChanged);
        Match();
        if (Current is null) Analyze();
        Log.Write($"{Settings.Docks.Count} docks known, attached: {Current?.Name ?? Finding?.Name ?? "none"}");
    }

    public void Dispose()
    {
        _disposed = true;
        _watcher?.Dispose();
        PInvoke.KillTimer(window.Handle, AnalyzeTimer);
        PInvoke.KillTimer(window.Handle, LearnTimer);
    }

    /// <summary>True if the timer belongs to this class.</summary>
    public bool OnTimer(nuint id)
    {
        if (id is not (AnalyzeTimer or LearnTimer)) return false;
        PInvoke.KillTimer(window.Handle, id);
        if (id == LearnTimer) CompareSnapshots();
        else
        {
            Match();
            if (Current is null && Learn == LearnPhase.None) Analyze();
            Observed?.Invoke();
            agent.StatusChanged();
        }
        return true;
    }

    // Runs on a system thread; a dock causes dozens of events, one scan at a time is enough.
    void OnDevicesChanged()
    {
        if (Interlocked.Exchange(ref _eventPending, 1) == 1) return;
        window.Post(() =>
        {
            Volatile.Write(ref _eventPending, 0);
            if (_disposed) return;
            Refresh();
            if (Learn == LearnPhase.WaitDocked) StartTimer(LearnTimer, LearnSettleTime);
        });
    }

    public void Refresh()
    {
        var present = Match();
        Observed?.Invoke();
        if (observeOnly || (Current is null && Settings.DetectDocks && present.Exists(d => !_analyzed.Contains(d.InstanceId))))
            StartTimer(AnalyzeTimer, AnalyzeSettleTime);
    }

    List<DeviceInfo> Match()
    {
        var present = DeviceQuery.PresentDockDevices();
        Current = DockMatcher.Find(Settings.Docks, present);
        return present;
    }

    void Analyze()
    {
        Finding = null;
        if (!Settings.DetectDocks && !observeOnly) return;
        var devices = DeviceQuery.DevicesForAnalysis();
        _analyzed.Clear();
        _analyzed.UnionWith(devices.Select(d => d.InstanceId));
        if (DockBook.NewFinding(Settings.Docks, devices) is not { } finding) return;
        Log.Write($"detected: {finding.Confidence} '{finding.Name}', {finding.Devices.Count} built-in devices");
        if (observeOnly) { Finding = finding; return; }

        var dock = DockBook.Add(Settings.Docks, finding);
        agent.SaveSettings();
        if (dock.Origin == DockOrigin.Automatic)
        {
            Current = dock;
            agent.Notify("DockWake", Strings.DockDetected(dock.Name));
        }
        else agent.Notify("DockWake", Strings.AskDock(dock.Name));
    }

    // --- editing the list

    public void Rename(string? id, string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        Edit(id, d => d.Name = name.Trim()[..Math.Min(name.Trim().Length, 80)]);
    }

    public void Enable(string? id, bool enabled) => Edit(id, d => d.Enabled = enabled);

    /// <summary>Without an id: the dock found during the setup.</summary>
    public void Decide(string? id, bool isDock)
    {
        if (id is null)
        {
            if (Finding is not { } f) return;
            Settings.Docks.Add(f.ToProfile(isDock ? DockOrigin.Confirmed : DockOrigin.Rejected));
            Finding = null;
            Changed();
        }
        else Edit(id, d => (d.Origin, d.Enabled) = (isDock ? DockOrigin.Confirmed : DockOrigin.Rejected, true));
    }

    public void Remove(string? id)
    {
        if (Settings.Docks.RemoveAll(d => d.Id == id) > 0) Changed();
    }

    public void DetectionChanged() => Changed();

    void Edit(string? id, Action<DockProfile> change)
    {
        if (Settings.Docks.Find(d => d.Id == id) is not { } dock) return;
        change(dock);
        Changed();
    }

    void Changed()
    {
        agent.SaveSettings();
        Match();
        if (Current is null) Analyze();
        ListChanged?.Invoke();
        agent.StatusChanged();
    }

    // --- learning

    public void StartLearning() => SetLearn(LearnPhase.WaitUndocked);

    public void DockIsUnplugged()
    {
        if (Learn != LearnPhase.WaitUndocked) return;
        _undocked = DeviceQuery.PresentDevices();
        Log.Write($"learning: {_undocked.Count} devices without dock");
        SetLearn(LearnPhase.WaitDocked);
    }

    public void CancelLearning()
    {
        if (Learn == LearnPhase.None) return;
        PInvoke.KillTimer(window.Handle, LearnTimer);
        _undocked = null;
        Candidates = [];
        SetLearn(LearnPhase.None);
        Refresh();
    }

    public void SaveLearned(string? name, List<DockFingerprint>? devices)
    {
        // Only what was offered; the window does not decide what a device is called.
        var chosen = Candidates.Select(c => c.Fingerprint).Where(f => devices?.Contains(f) == true).ToList();
        if (Learn != LearnPhase.Choose || chosen.Count == 0) return;
        DockBook.AddLearned(Settings.Docks, new()
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = string.IsNullOrWhiteSpace(name) ? Strings.DockName(Settings.Docks.Count + 1) : name.Trim(),
            Devices = chosen,
        });
        CancelLearning();
        Changed();
    }

    void CompareSnapshots()
    {
        if (Learn != LearnPhase.WaitDocked || _undocked is null) return;
        var candidates = DockLearning.Compare(_undocked, DeviceQuery.PresentDevices());
        foreach (var c in candidates) Log.Write($"learning: {(c.Suggested ? "+" : "-")} {c.Fingerprint}");
        if (candidates.Count == 0) return;
        Candidates = [.. candidates];
        SetLearn(LearnPhase.Choose);
    }

    void SetLearn(LearnPhase phase)
    {
        Learn = phase;
        agent.StatusChanged();
    }

    void StartTimer(nuint id, TimeSpan delay) => PInvoke.SetTimer(window.Handle, id, (uint)delay.TotalMilliseconds, null);
}
