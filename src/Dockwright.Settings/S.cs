using System.Globalization;
using Dockwright.Core.DockWake;

namespace Dockwright.Settings;

/// <summary>All texts of the window. Pages are created again after a language change.</summary>
public static class S
{
    static readonly bool WindowsIsGerman = CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "de" || CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de";

    public static bool German { get; private set; } = WindowsIsGerman;
    public static void SetLanguage(string? language) => German = language is null ? WindowsIsGerman : language == "de";
    static string T(string en, string de) => German ? de : en;

    // Navigation
    public static string Overview => T("Overview", "Übersicht");
    public static string Docks => "Docks";
    public static string General => T("General", "Allgemein");
    public static string Info => T("About", "Info");

    // Overview
    public static string DryRun => T("Dry run: Dockwright only logs what it would do.", "Trockenlauf: Dockwright protokolliert nur, was es tun würde.");
    public static string Policy => T("Your organization sets what happens when you close the lid. Dockwright leaves it unchanged.",
        "Deine Organisation gibt vor, was beim Zuklappen passiert. Dockwright lässt das unverändert.");
    public static string Question(string name) => T($"Is “{name}” a docking station?", $"Ist „{name}“ ein Dock?");
    public static string QuestionHint => T("Dockwright is not sure. Until you answer, nothing happens.", "Dockwright ist sich nicht sicher. Bis du antwortest, passiert nichts.");
    public static string Yes => T("Yes, it is a dock", "Ja, das ist ein Dock");
    public static string No => T("No", "Nein");
    public static string Actions => T("Actions", "Aktionen");
    public static string RestartNow => T("Restart Explorer now", "Explorer jetzt neu starten");
    public static string RestartNowHint => T("The taskbar disappears for a few seconds.", "Die Taskleiste verschwindet für ein paar Sekunden.");
    public static string Restart => T("Restart", "Neu starten");
    public static string PauseTitle => T("Pause automation", "Automatik pausieren");
    public static string PauseHint => T("Windows behaves as if Dockwright were not running.", "Windows verhält sich so, als würde Dockwright nicht laufen.");
    public static string PausedNow => T("Paused", "Pausiert");
    public static string Pause => T("Pause", "Pausieren");
    public static string PauseHour => T("For 1 hour", "Für 1 Stunde");
    public static string PauseUntilRestart => T("Until Dockwright restarts", "Bis zum Neustart von Dockwright");
    public static string Resume => T("Resume", "Fortsetzen");
    public static string Recent => T("Recent actions", "Letzte Aktionen");
    public static string NothingYet => T("Nothing has happened yet.", "Bisher ist nichts passiert.");

    // DockWake
    public static string ModuleOn => T("Turn DockWake on", "DockWake einschalten");
    public static string ModuleHint => T("Restarts Explorer when docking and keeps the laptop awake while docked.", "Startet beim An- und Abdocken den Explorer neu und hält das Notebook am Dock wach.");
    public static string Explorer => "Explorer";
    public static string RestartOnDock => T("Restart when docking", "Beim Anstecken neu starten");
    public static string RestartOnUndock => T("Restart when undocking", "Beim Abstecken neu starten");
    public static string ReopenFolders => T("Reopen folders afterwards", "Ordner danach wieder öffnen");
    public static string ReopenFoldersHint => T("Tabs are opened as separate windows.", "Tabs werden als einzelne Fenster geöffnet.");
    public static string Awake => T("When not used at the dock", "Bei Nichtbenutzung am Dock");
    public static string DisplayOff => T("Turn the screen off", "Bildschirm ausschalten");
    public static string SleepAfter => T("Go to sleep", "In den Energiesparmodus wechseln");
    public static string SleepAfterHint => T("While the screen never turns off, the laptop does not go to sleep either.", "Wenn der Bildschirm nie ausgeht, geht auch das Notebook nicht in den Energiesparmodus.");
    public static string LockAfter => T("Lock", "Sperren");
    public static string LockAfterHint => T("Only while nobody uses it. A playing video or a call counts as use.", "Nur wenn niemand das Notebook benutzt. Ein laufendes Video oder ein Anruf zählt als Benutzung.");
    public static string Never => T("Never", "Nie");
    public static string After(int minutes) => minutes % 60 == 0
        ? minutes == 60 ? T("After 1 hour", "Nach 1 Stunde") : T($"After {minutes / 60} hours", $"Nach {minutes / 60} Stunden")
        : minutes == 1 ? T("After 1 minute", "Nach 1 Minute") : T($"After {minutes} minutes", $"Nach {minutes} Minuten");
    public static string TimeoutPolicy => T("Your organization sets screen or sleep times. Dockwright leaves those unchanged.", "Deine Organisation gibt Zeiten für Bildschirm oder Energiesparmodus vor. Dockwright lässt diese unverändert.");
    public static string Lid => T("Lid", "Deckel");
    public static string StayAwakeLidClosed => T("Keep running with the lid closed", "Zugeklappt weiterlaufen");
    public static string StayAwakeLidClosedHint => T("While docked, Dockwright sets the Windows lid action to “Do nothing” and restores it afterwards.",
        "Am Dock stellt Dockwright die Windows-Einstellung fürs Zuklappen auf „Nichts unternehmen“ und danach wieder zurück.");
    public static string Battery => T("On battery without a dock", "Im Akkubetrieb ohne Dock");
    public static string Grace => T("Grace period after closing the lid", "Schonfrist nach dem Zuklappen");
    public static string GraceHint => T("Leaves you time to plug in the dock. Not used below 15 % battery.", "So bleibt Zeit, das Dock anzustecken. Gilt nicht unter 15 % Akku.");
    public static string GraceMinutes => T("Length in minutes", "Dauer in Minuten");
    public static string LockOnClose => T("Lock when closing the lid", "Beim Zuklappen sperren");
    public static string Advanced => T("Advanced", "Erweitert");
    public static string UndockDelay => T("Delay after undocking with the lid closed", "Verzögerung nach dem Abstecken bei geschlossenem Deckel");
    public static string UndockDelayHint => T("Seconds until your normal lid action is carried out.", "Sekunden, bis deine normale Aktion fürs Zuklappen ausgeführt wird.");
    public static string Debounce => T("Settling time of the dock", "Beruhigungszeit des Docks");
    public static string DebounceHint => T("Seconds the dock has to stay connected or disconnected before anything happens.", "Sekunden, die das Dock an- oder abgesteckt bleiben muss, bevor etwas passiert.");

    // Docks
    public static string DetectDocks => T("Detect docks automatically", "Docks automatisch erkennen");
    public static string DetectDocksHint => T("New docks are added by themselves. Known docks keep working when this is off.", "Neue Docks werden von selbst hinzugefügt. Bekannte Docks funktionieren auch ohne diese Option.");
    public static string KnownDocks => T("Known docks", "Bekannte Docks");
    public static string NoDocks => T("No docks yet. Plug one in, it will appear here.", "Noch keine Docks. Steck eins an, dann erscheint es hier.");
    public static string Rejected => T("Not docks", "Keine Docks");
    public static string NotDetected => T("Dock not detected?", "Dock wird nicht erkannt?");
    public static string Learn => T("Teach", "Anlernen");
    public static string LearnManually => T("Teach it manually", "Manuell anlernen");
    public static string Origin(DockOrigin o) => o switch
    {
        DockOrigin.Automatic => T("Detected automatically", "Automatisch erkannt"),
        DockOrigin.Confirmed => T("Confirmed by you", "Von dir bestätigt"),
        DockOrigin.Learned => T("Taught by you", "Von dir angelernt"),
        DockOrigin.Rejected => T("You said this is not a dock", "Von dir abgelehnt"),
        _ => T("Waiting for your answer", "Wartet auf deine Antwort"),
    };
    public static string Attached => T("connected", "angesteckt");
    public static string Name => "Name";
    public static string Rename => T("Rename", "Umbenennen");
    public static string NotADock => T("This is not a dock", "Das ist kein Dock");
    public static string NotADockHint => T("Dockwright ignores this device from now on.", "Dockwright ignoriert dieses Gerät ab jetzt.");
    public static string AllowAgain => T("Allow again", "Wieder zulassen");
    public static string Remove => T("Remove", "Entfernen");
    public static string RemoveHint => T("It is detected again the next time you plug it in.", "Beim nächsten Anstecken wird es neu erkannt.");
    public static string RecognizedBy(int n) => T($"Recognized by {n} built-in devices", $"Erkannt an {n} fest eingebauten Geräten");
    public static string UseDock(string name) => T($"Use {name}", $"{name} verwenden");

    // Learning
    public static string LearnTitle => T("Teach a dock", "Dock anlernen");
    public static string LearnStep1 => T("Open the laptop if it is closed. Then unplug the dock and wait a few seconds.", "Klappe das Notebook auf, falls es zu ist. Steck dann das Dock ab und warte ein paar Sekunden.");
    public static string LearnStep1Done => T("Dock is unplugged", "Dock ist abgesteckt");
    public static string LearnStep2 => T("Now plug the dock in. The next step appears by itself after about 6 seconds.", "Steck das Dock jetzt an. Nach etwa 6 Sekunden geht es von selbst weiter.");
    public static string LearnStep3 => T("These devices were added. Keep only those built into the dock selected, not your mouse or a USB stick.",
        "Diese Geräte sind dazugekommen. Lass nur ausgewählt, was fest im Dock steckt, also nicht Maus oder USB-Stick.");
    public static string Save => T("Save", "Speichern");
    public static string Cancel => T("Cancel", "Abbrechen");

    // General
    public static string Autostart => T("Start with Windows", "Mit Windows starten");
    public static string Notifications => T("Show notifications", "Benachrichtigungen anzeigen");
    public static string Language => T("Language", "Sprache");
    public static string LanguageWindows => T("Same as Windows", "Wie Windows");
    public static string Theme => T("Appearance", "Design");
    public static string ThemeHint => T("Settings window and menu", "Einstellungsfenster und Menü");
    public static string ThemeLight => T("Light", "Hell");
    public static string ThemeDark => T("Dark", "Dunkel");
    public static string AutoUpdate => T("Update automatically", "Automatisch aktualisieren");
    public static string AutoUpdateHint => T("Asks GitHub once a day for a new version. This is the only time Dockwright uses the internet.",
        "Fragt einmal am Tag bei GitHub nach einer neuen Version. Nur dafür nutzt Dockwright das Internet.");

    // Info
    public static string Version(string v) => T($"Version {v}", $"Version {v}");
    public static string Tagline => T("A small helper for docking stations", "Ein kleiner Helfer für Docks");
    public static string Updates => "Updates";
    public static string CheckNow => T("Check now", "Jetzt prüfen");
    public static string InstallNow => T("Install now", "Jetzt installieren");
    public static string Details => T("Open download page", "Downloadseite öffnen");
    public static string UpdateUnknown => T("Not checked yet", "Noch nicht geprüft");
    public static string UpdateChecking => T("Checking…", "Wird geprüft…");
    public static string UpdateNone => T("Dockwright is up to date", "Dockwright ist aktuell");
    public static string UpdateAvailable(string? v) => T($"Version {v} is available", $"Version {v} ist verfügbar");
    public static string UpdateReady(string? v) => T($"Version {v} is ready and will be installed at the next start", $"Version {v} ist bereit und wird beim nächsten Start installiert");
    public static string UpdateReadyForAll(string? v) => T($"Version {v} is ready. Installing needs administrator permission.", $"Version {v} ist bereit. Zum Installieren sind Administratorrechte nötig.");
    public static string UpdateFailed => T("The check did not work. Details are in the log.", "Die Prüfung hat nicht geklappt. Details stehen im Protokoll.");
    public static string ShowSetup => T("Show setup again", "Einrichtung erneut anzeigen");
    public static string Show => T("Show", "Anzeigen");
    public static string OpenLog => T("Open log", "Protokoll öffnen");
    public static string Open => T("Open", "Öffnen");
    public static string SourceCode => T("Source code on GitHub", "Quellcode auf GitHub");
    public static string Contact => T("Contact", "Kontakt");

    // Setup
    public static string StepOf(int n, int of) => T($"Step {n} of {of}", $"Schritt {n} von {of}");
    public static string Skip => T("Skip", "Überspringen");
    public static string Back => T("Back", "Zurück");
    public static string Next => T("Next", "Weiter");
    public static string Finish => T("Finish", "Fertig");
    public static string WelcomeTitle => T("Welcome to Dockwright", "Willkommen bei Dockwright");
    public static string WelcomeText => T("Dockwright notices when you plug your laptop into a dock or unplug it. At the dock it stays awake, even with the lid closed. When you leave, your normal power settings apply again.",
        "Dockwright merkt, wenn du dein Notebook an ein Dock ansteckst oder absteckst. Am Dock bleibt es wach, auch zugeklappt. Danach gelten wieder deine normalen Energieeinstellungen.");
    public static string WelcomeTray => T("It runs quietly in the notification area next to the clock.", "Es läuft unauffällig im Infobereich neben der Uhr.");
    public static string DockedCaption => T("Plugged in: stays awake", "Angesteckt: bleibt wach");
    public static string UndockedCaption => T("Unplugged: like always", "Abgesteckt: wie immer");
    public static string DockTitle => T("Your dock", "Dein Dock");
    public static string DockWaiting => T("Plug in your dock", "Steck dein Dock an");
    public static string DockWaitingHint => T("It appears here by itself after a few seconds. You can also do this later.", "Es erscheint nach ein paar Sekunden von selbst. Du kannst das auch später machen.");
    public static string DockFound(string name) => T($"Detected: {name}", $"Erkannt: {name}");
    public static string DockFoundHint => T("Is that right?", "Stimmt das?");
    public static string DockUnsureHint => T("Dockwright is not sure whether this is a dock.", "Dockwright ist sich nicht sicher, ob das ein Dock ist.");
    public static string DockKnownHint => T("This dock is set up.", "Dieses Dock ist eingerichtet.");
    public static string LearnLink => T("Dock not detected? Teach it manually", "Dock wird nicht erkannt? Manuell anlernen");
    public static string Right => T("That's right", "Stimmt");
    public static string WhatTitle => T("What should happen?", "Was soll passieren?");
    public static string SetupRestartDock => T("Restart Explorer when plugging in", "Explorer beim Anstecken neu starten");
    public static string SetupRestartUndock => T("Restart Explorer when unplugging", "Explorer beim Abstecken neu starten");
    public static string SetupRestartHint => T("Keeps icons sharp and folder columns the right width when your screens use different scaling. The taskbar disappears for a moment.", "So bleiben Symbole scharf und Ordnerspalten richtig breit, wenn deine Bildschirme verschieden skaliert sind. Die Taskleiste verschwindet dafür kurz.");

    public static string StayAwake => T("Never sleep at the dock", "Am Dock nie in den Energiesparmodus");
    public static string StayAwakeHint => T("The laptop does not go to sleep while it is plugged into the dock.", "Das Notebook geht nicht in den Energiesparmodus, solange es am Dock hängt.");
    public static string SetupLidHint => T("You can close the laptop and keep working on your monitor.", "Du kannst das Notebook zuklappen und am Monitor weiterarbeiten.");
    public static string SetupLidNote => T("For this, Dockwright temporarily changes the Windows setting for closing the lid. It is restored when you exit Dockwright.",
        "Dafür ändert Dockwright vorübergehend die Windows-Einstellung fürs Zuklappen. Beim Beenden wird sie zurückgestellt.");
    public static string BackgroundTitle => T("In the background", "Im Hintergrund");
    public static string AutostartHint => T("So it is there when you plug in your dock.", "Damit es da ist, wenn du dein Dock ansteckst.");
    public static string DoneTitle => T("All set", "Fertig");
    public static string DoneTray => T("Double-click the icon next to the clock to open the settings. Right-click it for the menu.", "Doppelklick auf das Symbol neben der Uhr öffnet die Einstellungen, Rechtsklick das Menü.");
    public static string DoneLater => T("You can change everything later in the settings.", "Alles lässt sich später in den Einstellungen ändern.");
    public static string SummaryDock(string? name) => name is null ? T("No dock yet, it is detected when you plug it in", "Noch kein Dock, es wird beim Anstecken erkannt") : T($"Dock: {name}", $"Dock: {name}");
    public static string On => T("on", "an");
    public static string Off => T("off", "aus");
    public static string OnLabel => T("On", "Ein");
    public static string OffLabel => T("Off", "Aus");
    public static string SummaryLine(string what, bool on) => $"{what}: {(on ? On : Off)}";
}
