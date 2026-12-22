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
    public static string Docked(string? name) => name is null ? T("Docked, staying awake", "Angedockt, bleibt aktiv") : T($"Docked at {name}, staying awake", $"Angedockt an {name}, bleibt aktiv");
    public static string Undocked => T("Undocked", "Abgedockt");
    public static string NoDock => T("No dock learned yet", "Noch kein Dock angelernt");
    public static string PausedStatus => T("Paused", "Pausiert");
    public static string RestartExplorer => T("Restart Explorer now", "Explorer jetzt neu starten");
    public static string PauseHour => T("Pause for 1 hour", "Automatik 1 Stunde pausieren");
    public static string PauseUntilRestart => T("Pause until restart", "Automatik bis zum Neustart pausieren");
    public static string Unpause => T("Resume automation", "Automatik fortsetzen");
    public static string Learn => T("Learn a dock…", "Dock anlernen…");
    public static string LearnCancel => T("Cancel learning", "Anlernen abbrechen");
    public static string LearnUndocked => T("Dock is unplugged, continue", "Dock ist abgesteckt, weiter");
    public static string LearnStep1 => T("Step 1 of 2: open the lid, unplug the dock, wait a few seconds, then choose “Dock is unplugged, continue” in this menu.",
        "Schritt 1 von 2: Deckel aufklappen, Dock abstecken, ein paar Sekunden warten, dann hier im Menü „Dock ist abgesteckt, weiter“ wählen.");
    public static string LearnStep2 => T("Step 2 of 2: plug the dock in now. The rest happens by itself.",
        "Schritt 2 von 2: Jetzt das Dock anstecken. Der Rest geht von selbst.");
    public static string LearnDone(string name, int devices) => T($"“{name}” learned, recognized by {devices} built-in devices.", $"„{name}“ angelernt, erkannt an {devices} fest eingebauten Geräten.");
    public static string LearnNothing => T("Something was plugged in, but it does not look like a dock. Still waiting for the dock.",
        "Es wurde etwas angesteckt, das nicht nach einem Dock aussieht. Ich warte weiter auf das Dock.");
    public static string DockName(int number) => $"Dock {number}";
    public static string RestartDeferred => T("Explorer is still copying, moving or deleting files. It will be restarted when that is done.",
        "Der Explorer kopiert, verschiebt oder löscht noch Dateien. Der Neustart folgt, sobald das fertig ist.");
    public static string TaskbarMissing => T("Explorer could not be restarted. Press Ctrl+Shift+Esc and run explorer.exe.",
        "Der Explorer ließ sich nicht neu starten. Drücke Strg+Umschalt+Esc und starte explorer.exe.");
    public static string PolicyManaged => T("The lid action is set by a group policy and stays unchanged.", "Die Deckel-Aktion ist per Gruppenrichtlinie vorgegeben und bleibt unverändert.");
    public static string Elevated => T("Dockwright must not run as administrator.", "Dockwright darf nicht als Administrator laufen.");
    public static string PowerReason => T("DockWake keeps the laptop awake.", "DockWake hält das Notebook aktiv.");
}
