using Windows.Win32;

namespace Dockwright.Agent;

static class Strings
{
    const int German = 0x07;
    static bool _german = (PInvoke.GetUserDefaultUILanguage() & 0x3FF) == German;

    public static void SetLanguage(string? language)
        => _german = language is null ? (PInvoke.GetUserDefaultUILanguage() & 0x3FF) == German : language == "de";

    static string T(string en, string de) => _german ? de : en;

    public static string Exit => T("Exit", "Beenden");
    public static string Docked(string? name, bool awake) => (name is null ? T("Docked", "Angedockt") : T($"Docked at {name}", $"Angedockt an {name}")) + (awake ? T(", staying awake", ", bleibt aktiv") : "");
    public static string Undocked => T("Undocked", "Abgedockt");
    public static string NoDock => T("No dock detected yet", "Noch kein Dock erkannt");
    public static string PausedStatus => T("Paused", "Pausiert");
    public static string RestartExplorer => T("Restart Explorer now", "Explorer jetzt neu starten");
    public static string PauseHour => T("Pause for 1 hour", "Automatik 1 Stunde pausieren");
    public static string PauseUntilRestart => T("Pause until restart", "Automatik bis zum Neustart pausieren");
    public static string Unpause => T("Resume automation", "Automatik fortsetzen");
    public static string DockName(int number) => $"Dock {number}";
    public static string RestartDeferred => T("Explorer is still copying, moving or deleting files. It will be restarted when that is done.",
        "Der Explorer kopiert, verschiebt oder löscht noch Dateien. Der Neustart folgt, sobald das fertig ist.");
    public static string TaskbarMissing => T("Explorer could not be restarted. Press Ctrl+Shift+Esc and run explorer.exe.",
        "Der Explorer ließ sich nicht neu starten. Drücke Strg+Umschalt+Esc und starte explorer.exe.");
    public static string PolicyManaged => T("The lid action is set by a group policy and stays unchanged.", "Die Deckel-Aktion ist per Gruppenrichtlinie vorgegeben und bleibt unverändert.");
    public static string Elevated => T("Dockwright must not run as administrator.", "Dockwright darf nicht als Administrator laufen.");
    public static string PowerReason => T("DockWake keeps the laptop awake.", "DockWake hält das Notebook aktiv.");
    public static string ModuleOff => T("Turned off", "Ausgeschaltet");
    public static string Settings => T("Settings…", "Einstellungen…");
    public static string ContinueSetup => T("Continue setup…", "Einrichtung fortsetzen…");
    public static string SetupPending => T("Setup not finished yet", "Einrichtung noch nicht abgeschlossen");
    public static string SettingsMissing => T("The settings window is missing. Please install Dockwright again.", "Das Einstellungsfenster fehlt. Bitte installiere Dockwright neu.");
    public static string DockDetected(string name) => T($"Dock detected: {name}", $"Dock erkannt: {name}");
    public static string AskDock(string name) => T($"Is “{name}” a docking station? Click here to answer. Until then nothing happens.",
        $"Ist „{name}“ ein Dock? Klicke hier, um zu antworten. Bis dahin passiert nichts.");
    public static string IsDock(string name) => T($"“{name}” is a dock", $"„{name}“ ist ein Dock");
    public static string IsNoDock(string name) => T($"“{name}” is not a dock", $"„{name}“ ist kein Dock");
    public static string RecentAwake => T("Keeping the laptop awake", "Notebook wird aktiv gehalten");
    public static string RecentNormal => T("Normal power settings apply again", "Normale Energieeinstellungen gelten wieder");
    public static string RecentRules => T("Dock times for screen and sleep apply", "Dock-Zeiten für Bildschirm und Energiesparmodus gelten");
    public static string RecentIdleLock => T("Locked because the laptop was not used", "Gesperrt, weil das Notebook nicht benutzt wurde");
    public static string RecentLid => T("Lid action carried out", "Aktion fürs Zuklappen ausgeführt");
    public static string RecentLocked => T("Locked after closing the lid", "Nach dem Zuklappen gesperrt");
    public static string RecentRestart(bool failed) => failed ? T("Explorer restart failed", "Explorer-Neustart fehlgeschlagen") : T("Explorer restarted", "Explorer neu gestartet");
    public static string InstallUpdate(string version) => T($"Install version {version} now", $"Version {version} jetzt installieren");
    public static string UpdateReady(string version) => T($"Version {version} is ready and will be installed at the next start. You can also start it now from this menu.",
        $"Version {version} ist bereit und wird beim nächsten Start installiert. Über das Menü geht es auch sofort.");
    public static string UpdateReadyForAll(string version) => T($"Version {version} is ready. Click here to install it; Windows asks for administrator permission.",
        $"Version {version} ist bereit. Klicke hier zum Installieren; Windows fragt nach Administratorrechten.");
    public static string UpdateAvailable(string version) => T($"Version {version} is available. Click here for details.", $"Version {version} ist verfügbar. Klicke hier für Details.");
}
