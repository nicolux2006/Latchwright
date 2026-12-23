using System.Globalization;
using Latchwright.Core.Ipc;
using Latchwright.Core.Locking;

namespace Latchwright.Settings;

/// <summary>All texts of the window. Pages are created again after a language change.</summary>
public static class S
{
    static readonly bool WindowsIsGerman = CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "de" || CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de";

    public static bool German { get; private set; } = WindowsIsGerman;
    public static void SetLanguage(string? language) => German = language is null ? WindowsIsGerman : language == "de";
    static string T(string en, string de) => German ? de : en;

    public static string OnLabel => T("On", "Ein");
    public static string OffLabel => T("Off", "Aus");

    // Navigation
    public static string Overview => T("Overview", "Übersicht");
    public static string Lock => T("Lock", "Sperre");
    public static string HotkeyPage => T("Hotkey", "Tastenkürzel");
    public static string General => T("General", "Allgemein");
    public static string Updates => T("Updates", "Updates");
    public static string Info => T("About", "Info");

    // Overview
    public static string Status(PipeState s) => s switch
    {
        { Leaky: true } => T("Only partly locked", "Nur teilweise gesperrt"),
        { State: LockState.Locked } => T("Locked", "Gesperrt"),
        { State: LockState.Countdown or LockState.Arming } => T("Locks in a moment", "Sperrt gleich"),
        _ => T("Unlocked", "Nicht gesperrt"),
    };
    public static string LockedParts(LockOptions o) => (o.Keyboard, o.LocksMouse) switch
    {
        (true, true) => T("The hotkey locks keyboard and mouse.", "Das Kürzel sperrt Tastatur und Maus."),
        (true, false) => T("The hotkey locks the keyboard. The mouse stays free.", "Das Kürzel sperrt die Tastatur. Die Maus bleibt frei."),
        (false, true) => T("The hotkey locks the mouse. The keyboard stays free.", "Das Kürzel sperrt die Maus. Die Tastatur bleibt frei."),
        _ => T("Nothing is selected.", "Es ist nichts ausgewählt."),
    };
    public static string TakenBy(Hotkey hotkey) => T($"{HotkeyKeys.NameOf(hotkey)} is used by another program. Choose another hotkey.", $"{HotkeyKeys.NameOf(hotkey)} wird von einem anderen Programm verwendet. Wähle ein anderes Kürzel.");
    public static string NothingToLock => T("Locking is not possible because nothing is selected. Turn on keyboard or mouse.", "Sperren ist nicht möglich, weil nichts ausgewählt ist. Schalte Tastatur oder Maus ein.");
    public static string Untested => T("You have not tried the release hotkey yet. The next lock therefore ends by itself after 10 seconds.", "Du hast das Kürzel zum Freigeben noch nicht ausprobiert. Die nächste Sperre endet deshalb nach 10 Sekunden von selbst.");
    public static string LockNow => T("Lock now", "Jetzt sperren");
    public static string LockNowButton => T("Lock", "Sperren");
    public static string LockNowHint => T("Starts after 3 seconds, so you can read how to unlock.", "Beginnt nach 3 Sekunden, damit du lesen kannst, wie du freigibst.");
    public static string HowToUnlock => T("Unlock", "Freigeben");
    public static string HowToUnlockHint => T("Press this hotkey while locked.", "Drücke während der Sperre dieses Kürzel.");
    public static string Emergency => T("Emergency exit", "Notausstieg");
    public static string EmergencyHint => T("Always ends the lock and cannot be turned off. You can close the Windows screen with Esc.", "Beendet die Sperre immer und lässt sich nicht abschalten. Den Windows-Bildschirm schließt du mit Esc.");
    public static string EmergencySection => T("If nothing else works", "Wenn nichts mehr geht");
    public static string NotSecurity => T("Latchwright protects against accidental input, not against other people. It does not replace locking Windows with Win+L.", "Latchwright schützt vor versehentlichen Eingaben, nicht vor anderen Personen. Es ersetzt nicht die Windows-Sperre mit Win+L.");
    public static string Privacy => T("Your keys are never recorded: not in the log, not on the disk, not in error reports.", "Deine Tasten werden nie aufgezeichnet: nicht im Protokoll, nicht auf der Festplatte und nicht in Fehlerberichten.");

    // Lock
    public static string Keyboard => T("Keyboard", "Tastatur");
    public static string KeyboardHint => T("All keys except the hotkey to unlock", "Alle Tasten außer dem Kürzel zum Freigeben");
    public static string MediaKeys => T("Volume and media keys", "Lautstärke- und Medientasten");
    public static string Mouse => T("Mouse and touchpad", "Maus und Touchpad");
    public static string MouseHint => T("Pointer, buttons and wheel", "Zeiger, Tasten und Mausrad");
    public static string Movement => T("Movement", "Bewegung");
    public static string Clicks => T("Clicks", "Klicks");
    public static string Scrolling => T("Scrolling", "Scrollen");
    public static string AllowOthers => T("Allow input from other programs", "Eingaben anderer Programme erlauben");
    public static string AllowOthersHint => T("Remote control and the on-screen keyboard keep working. Volume and media keys stay locked.", "Fernsteuerung und Bildschirmtastatur funktionieren weiter. Lautstärke- und Medientasten bleiben gesperrt.");
    public static string AutoReleaseSection => T("Duration", "Dauer");
    public static string AutoRelease => T("Unlock automatically", "Automatisch freigeben");
    public static string AutoReleaseHint => T("Counts from the start of the lock", "Zählt ab Beginn der Sperre");
    public static string Never => T("Never", "Nie");
    public static string Minutes(int m) => m == 1 ? T("After 1 minute", "Nach 1 Minute") : T($"After {m} minutes", $"Nach {m} Minuten");
    public static string Messages => T("Messages", "Meldungen");
    public static string ShowMessages => T("Show when it locks and unlocks", "Sperren und Freigeben anzeigen");
    public static string ShowMessagesHint => T("A short message above the taskbar", "Kurze Meldung über der Taskleiste");
    public static string Hint => T("Hint while locked", "Hinweis während der Sperre");
    public static string HintHint => T("Shows how to unlock when somebody uses a locked device", "Zeigt, wie man freigibt, wenn jemand ein gesperrtes Gerät benutzt");
    public static string Sound => T("Sound", "Ton");
    public static string SoundHint => T("A quiet sound when it locks and unlocks", "Leiser Ton beim Sperren und Freigeben");
    public static string Limits => T("Limits", "Grenzen");
    public static string LimitsTitle => T("What cannot be locked", "Was sich nicht sperren lässt");
    public static string LimitsHint => T("Windows does not allow it, or it is not reliable", "Windows lässt es nicht zu, oder es ist nicht zuverlässig");
    public static string LimitAdmin => T("Programs with administrator rights", "Programme mit Administratorrechten");
    public static string LimitAdminHint => T("While one is in front, it still receives input. Latchwright then shows that it is only partly locked.", "Ist eines im Vordergrund, kommen Eingaben dort weiter an. Latchwright zeigt dann, dass nur teilweise gesperrt ist.");
    public static string LimitGames => T("Some games", "Manche Spiele");
    public static string LimitGamesHint => T("Games that read the mouse directly may still react to it.", "Spiele, die die Maus direkt auslesen, können weiter auf sie reagieren.");
    public static string LimitTouch => T("Touchscreen and pen", "Touchscreen und Stift");
    public static string LimitTouchHint => T("They are not locked in this version.", "Sie werden in dieser Version nicht gesperrt.");
    public static string LimitGestures => T("Touchpad gestures with three or four fingers", "Touchpad-Gesten mit drei oder vier Fingern");
    public static string LimitGesturesHint => T("Windows handles them itself. They may still work.", "Windows verarbeitet sie selbst. Sie können weiter funktionieren.");
    public static string LimitKeys => T("Special keys of the device", "Sondertasten des Geräts");
    public static string LimitKeysHint => T("The power button and Ctrl+Alt+Del always work. Some Fn keys, for example for brightness, may work too.", "Ein/Aus-Taste und Strg+Alt+Entf funktionieren immer. Manche Fn-Tasten, etwa für die Helligkeit, können ebenfalls funktionieren.");

    // Hotkey
    public static string LockHotkey => T("Hotkey to lock", "Kürzel zum Sperren");
    public static string LockHotkeyHint => T("Also unlocks, unless you choose another one for that", "Gibt auch wieder frei, außer du wählst dafür ein anderes");
    public static string Separate => T("Separate hotkey to unlock", "Eigenes Kürzel zum Freigeben");
    public static string SeparateHint => T("Useful if the same keys are easily pressed twice", "Praktisch, wenn dieselben Tasten leicht zweimal gedrückt werden");
    public static string UnlockHotkey => T("Hotkey to unlock", "Kürzel zum Freigeben");
    public static string PressHotkey => T("Press your hotkey", "Drücke dein Kürzel");
    public static string NeedsModifier => T("Add Ctrl, Alt, Shift or Win", "Strg, Alt, Umschalt oder Win dazu");
    public static string TryHint => T("Latchwright locks for a trial of 10 seconds. Unlock with the new hotkey and it is saved. Otherwise the old one stays.", "Latchwright sperrt zur Probe für 10 Sekunden. Gib mit dem neuen Kürzel frei, dann wird es gespeichert. Sonst bleibt das alte.");
    public static string TryAndApply => T("Try and apply", "Ausprobieren und übernehmen");
    public static string Discard => T("Discard", "Verwerfen");
    public static string Verdict(HotkeyVerdict verdict, Hotkey hotkey) => verdict switch
    {
        HotkeyVerdict.Reserved => T($"{HotkeyKeys.NameOf(hotkey)} belongs to Windows and cannot be used.", $"{HotkeyKeys.NameOf(hotkey)} gehört Windows und lässt sich nicht verwenden."),
        HotkeyVerdict.Common => T($"{HotkeyKeys.NameOf(hotkey)} is used by many programs. It will no longer work there.", $"{HotkeyKeys.NameOf(hotkey)} wird von vielen Programmen verwendet. Dort funktioniert es dann nicht mehr."),
        HotkeyVerdict.Types => T($"{HotkeyKeys.NameOf(hotkey)} is the same as AltGr and types a character. You will not be able to type it any more.", $"{HotkeyKeys.NameOf(hotkey)} entspricht AltGr und schreibt ein Zeichen. Du kannst es dann nicht mehr tippen."),
        _ => T("Use at least one of Ctrl, Alt, Shift or Win with another key, or a function key.", "Nimm mindestens Strg, Alt, Umschalt oder Win mit einer weiteren Taste, oder eine Funktionstaste."),
    };
    public static string? Trial(TrialResult result) => result switch
    {
        TrialResult.Running => T("The trial is running. Unlock with your hotkey.", "Die Probe läuft. Gib mit deinem Kürzel frei."),
        TrialResult.Succeeded => T("The hotkey works and is saved.", "Das Kürzel funktioniert und ist gespeichert."),
        TrialResult.Failed => T("The trial ended without the hotkey. Nothing was changed.", "Die Probe endete ohne das Kürzel. Es wurde nichts geändert."),
        TrialResult.Taken => T("Another program already uses this hotkey. Choose a different one.", "Ein anderes Programm verwendet dieses Kürzel schon. Wähle ein anderes."),
        TrialResult.Refused => T("This hotkey cannot be used.", "Dieses Kürzel lässt sich nicht verwenden."),
        _ => null,
    };

    // General
    public static string Autostart => T("Start with Windows", "Mit Windows starten");
    public static string AutostartHint => T("So the hotkey works right after you sign in. Nothing is ever locked at the start.", "Damit das Kürzel gleich nach der Anmeldung funktioniert. Beim Start ist nie etwas gesperrt.");
    public static string Theme => T("Appearance", "Design");
    public static string ThemeHint => T("Settings window, menu and messages", "Einstellungsfenster, Menü und Meldungen");
    public static string ThemeLight => T("Light", "Hell");
    public static string ThemeDark => T("Dark", "Dunkel");
    public static string SameAsWindows => T("Same as Windows", "Wie Windows");
    public static string Language => T("Language", "Sprache");

    // Updates
    public static string AutoUpdate => T("Download and install updates automatically", "Updates automatisch herunterladen und installieren");
    public static string AutoUpdateHint => T("Asks GitHub once a day for a new version. This is the only time Latchwright uses the internet by itself.", "Fragt einmal am Tag bei GitHub nach einer neuen Version. Nur dafür geht Latchwright von selbst ins Internet.");
    public static string UpdateTitle => T("Check for updates", "Nach Updates suchen");
    public static string CheckNow => T("Check now", "Jetzt suchen");
    public static string InstallNow => T("Install now", "Jetzt installieren");
    public static string TryAgain => T("Try again", "Erneut versuchen");
    public static string UpdateSafety => T("Updates are only installed if their signature is valid, and never while something is locked.", "Updates werden nur mit gültiger Signatur installiert und nie, während etwas gesperrt ist.");
    public static string UpdateState(PipeState s) => s.Update switch
    {
        UpdatePhase.Checking => T("Checking and downloading…", "Wird gesucht und heruntergeladen…"),
        UpdatePhase.UpToDate => T("Latchwright is up to date", "Latchwright ist aktuell"),
        UpdatePhase.Ready => T($"Version {s.UpdateVersion} is ready to install. Latchwright restarts for this.", $"Version {s.UpdateVersion} ist bereit zur Installation. Latchwright startet dafür neu."),
        UpdatePhase.Installing => T($"Installing version {s.UpdateVersion}…", $"Version {s.UpdateVersion} wird installiert…"),
        UpdatePhase.RolledBack => T($"Version {s.UpdateVersion} did not start. The previous version was restored.", $"Version {s.UpdateVersion} ließ sich nicht starten. Die vorige Version wurde wiederhergestellt."),
        UpdatePhase.LowBattery => T("The battery is below 20 %. Plug in the charger first.", "Der Akku ist unter 20 %. Schließe zuerst das Ladegerät an."),
        UpdatePhase.Failed => T("That did not work. Details are in the log.", "Das hat nicht geklappt. Details stehen im Protokoll."),
        _ => T("Asks GitHub for a new version", "Fragt bei GitHub nach einer neuen Version"),
    };

    // About
    public static string Version(string v) => $"Version {v}";
    public static string Tagline => T("Locks mouse and keyboard with a hotkey", "Sperrt Maus und Tastatur per Tastenkürzel");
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
    public static string WelcomeTitle => T("Welcome to Latchwright", "Willkommen bei Latchwright");
    public static string WelcomeText => T("Lock mouse and keyboard with a hotkey, for example to clean them or when a child or a cat is nearby. The screen stays visible and programs keep running.", "Sperre Maus und Tastatur mit einem Tastenkürzel, zum Beispiel zum Putzen oder wenn Kind oder Katze in der Nähe sind. Der Bildschirm bleibt sichtbar, und Programme laufen weiter.");
    public static string WelcomeLock => T("The same hotkey locks and unlocks. You choose it in the next step.", "Dasselbe Kürzel sperrt und gibt frei. Du wählst es im nächsten Schritt.");
    public static string WelcomeEmergency => T("Emergency exit: Ctrl+Alt+Del always ends the lock.", "Notausstieg: Strg+Alt+Entf beendet die Sperre immer.");
    public static string SetupHotkeyTitle => T("Your hotkey", "Dein Kürzel");
    public static string SetupHotkeyHint => T("Click the field and press the keys you want.", "Klicke auf das Feld und drücke die gewünschten Tasten.");
    public static string SetupLockTitle => T("What should be locked?", "Was sperren?");
    public static string SetupLockHint => T("You will find finer switches in the settings later.", "Feinere Schalter findest du später in den Einstellungen.");
    public static string SetupTryTitle => T("Try it", "Ausprobieren");
    public static string SetupTryHint => T("After 3 seconds, the lock starts and lasts at most 10 seconds. Press your hotkey to unlock. Ctrl+Alt+Del works too, but then the hotkey does not count as tried.", "Nach 3 Sekunden wird für höchstens 10 Sekunden gesperrt. Drücke dein Kürzel, um freizugeben. Strg+Alt+Entf geht auch, dann gilt das Kürzel aber nicht als ausprobiert.");
    public static string UnlockWith => T("Unlock with", "Freigeben mit");
    public static string SetupTryButton => T("Start 10-second trial", "Probe für 10 Sekunden starten");
    public static string DoneTitle => T("Finish", "Fertig");
    public static string DoneTray => T("Latchwright runs in the notification area of the taskbar, perhaps behind the arrow. Double-click the icon for the settings, right-click for the menu.", "Latchwright läuft im Infobereich der Taskleiste, eventuell hinter dem Pfeil. Ein Doppelklick auf das Symbol öffnet die Einstellungen, ein Rechtsklick das Menü.");
    public static string DoneNotSaved(Hotkey saved) => T($"You have not tried your new hotkey, so it is not saved. {HotkeyKeys.NameOf(saved)} stays in use.", $"Du hast dein neues Kürzel nicht ausprobiert, deshalb wird es nicht gespeichert. Es bleibt bei {HotkeyKeys.NameOf(saved)}.");
    public static string DoneTrial => T("You have not tried this hotkey, so the first lock ends by itself after 10 seconds.", "Du hast dieses Kürzel nicht ausprobiert. Die erste Sperre endet deshalb nach 10 Sekunden von selbst.");
}
