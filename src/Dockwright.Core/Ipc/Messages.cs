using System.Text.Json.Serialization;
using Dockwright.Core.DockWake;
using Dockwright.Core.Settings;

namespace Dockwright.Core.Ipc;

public enum PipeCommand
{
    SetOptions, SetGeneral, SetAutostart, SetModuleEnabled, SetDetectDocks,
    RestartExplorer, Pause, Unpause,
    RenameDock, EnableDock, RemoveDock, ConfirmDock, RejectDock,
    LearnStart, LearnUndocked, LearnSave, LearnCancel,
    ShowSetup, FinishSetup,
    CheckUpdate, InstallUpdate,
    OpenLog,
}

/// <summary>From the settings window to the agent, one JSON object per line. Unused fields stay null.</summary>
public sealed record PipeRequest
{
    public PipeCommand Command { get; set; }
    public string? Id { get; set; }
    public string? Text { get; set; }
    public bool? Flag { get; set; }
    public int? Minutes { get; set; }
    public DockWakeOptions? Options { get; set; }
    public GeneralSettings? General { get; set; }
    /// <summary>Hardware ids chosen in the learning wizard.</summary>
    public List<DockFingerprint>? Devices { get; set; }
}

public sealed record GeneralSettings(string? Language, string? Theme, bool Notifications, bool AutoUpdate);

public sealed record RecentAction(DateTimeOffset Time, string Text);

public enum LearnPhase { None, WaitUndocked, WaitDocked, Choose }

public enum UpdatePhase { Unknown, Checking, UpToDate, Available, Ready, Failed }

/// <summary>From the agent to the settings window: always the complete state.</summary>
public sealed class PipeState
{
    public AppSettings Settings { get; set; } = new();
    public string Version { get; set; } = "";
    public bool Autostart { get; set; }
    public bool Docked { get; set; }
    public bool Paused { get; set; }
    public bool OnBattery { get; set; }
    public bool PolicyManaged { get; set; }
    /// <summary>A group policy sets the display or sleep timeout.</summary>
    public bool TimeoutsManaged { get; set; }
    public string Status { get; set; } = "";
    /// <summary>Id of the attached dock, also while the module does nothing.</summary>
    public string? DockId { get; set; }
    /// <summary>During setup: a dock that is attached but not stored yet.</summary>
    public string? FoundName { get; set; }
    public bool FoundCertain { get; set; }
    public bool ShowSetup { get; set; }
    public LearnPhase Learn { get; set; }
    public List<DockCandidate> Candidates { get; set; } = [];
    public UpdatePhase Update { get; set; }
    public string? UpdateVersion { get; set; }
    public List<RecentAction> Recent { get; set; } = [];
    /// <summary>Counts up when the window should come to the front.</summary>
    public int Activate { get; set; }
    public bool DryRun { get; set; }
    /// <summary>Portable copies are told about updates but do not install them.</summary>
    public bool Portable { get; set; }
    /// <summary>Installed for all users: installing an update needs an administrator.</summary>
    public bool ForAllUsers { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = false, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(PipeRequest))]
[JsonSerializable(typeof(PipeState))]
public sealed partial class PipeJson : JsonSerializerContext;

public static class PipeName
{
    /// <summary>One pipe per Windows session.</summary>
    public static string For(int sessionId) => $"Dockwright.Settings.{sessionId}{InstanceName.Suffix}";
}
