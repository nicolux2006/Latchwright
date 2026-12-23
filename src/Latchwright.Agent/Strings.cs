using Latchwright.Core.Locking;
using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Latchwright.Agent;

static class Strings
{
    const int GermanId = 0x07;
    public static bool German { get; private set; } = IsWindowsGerman;
    static bool IsWindowsGerman => (PInvoke.GetUserDefaultUILanguage() & 0x3FF) == GermanId;

    public static void SetLanguage(string? language) => German = language is null ? IsWindowsGerman : language == "de";

    static string T(string en, string de) => German ? de : en;

    static string? LayoutName(uint key) => PInvoke.MapVirtualKey(key, MAP_VIRTUAL_KEY_TYPE.MAPVK_VK_TO_CHAR) is > 0x20 and var c ? char.ToUpperInvariant((char)(c & 0xFFFF)).ToString() : null;
    public static IReadOnlyList<string> Keys(Hotkey hotkey) => HotkeyText.Keys(hotkey, German, LayoutName);
    public static string Name(Hotkey hotkey) => HotkeyText.Format(hotkey, German, LayoutName);

    public static string LockNow => T("Lock now", "Jetzt sperren");
    public static string LockedMenu(Hotkey unlock) => T($"Locked – unlock with {Name(unlock)}", $"Gesperrt – freigeben mit {Name(unlock)}");
    public static string Settings => T("Settings…", "Einstellungen…");
    public static string ContinueSetup => T("Continue setup…", "Einrichtung fortsetzen…");
    public static string Exit => T("Exit", "Beenden");
    public static string SettingsMissing => T("The settings window is missing. Please install Latchwright again.", "Das Einstellungsfenster fehlt. Bitte installiere Latchwright neu.");
    public static string HotkeyTaken(Hotkey hotkey) => T($"{Name(hotkey)} is already used by another program. Choose another hotkey in the settings.", $"{Name(hotkey)} wird schon von einem anderen Programm verwendet. Wähle in den Einstellungen ein anderes Kürzel.");

    public static string TipFree(Hotkey hotkey) => T($"Unlocked – lock with {Name(hotkey)}", $"Frei – sperren mit {Name(hotkey)}");
    public static string TipSetup => T("Setup not finished yet", "Einrichtung noch nicht abgeschlossen");
    public static string TipLeaky => T("Partly locked: a program with administrator rights is in front", "Nur teilweise gesperrt: Ein Programm mit Administratorrechten ist im Vordergrund");

    public static string Locked => T("Locked", "Gesperrt");
    public static string TrialLocked => T("Trial: locked for 10 seconds", "Probe: 10 Sekunden gesperrt");
    public static string PartlyLocked => T("Only partly locked", "Nur teilweise gesperrt");
    public static string LeakyDetail => T("A program with administrator rights is in front. It still receives your input.", "Ein Programm mit Administratorrechten ist im Vordergrund. Deine Eingaben kommen dort weiterhin an.");
    public static string UnlockWith => T("Unlock with", "Freigeben mit");
    public static string LocksIn(int seconds) => T($"Locks in {seconds}", $"Sperrt in {seconds}");
    public static string Unlocked => T("Unlocked", "Freigegeben");

    /// <summary>Null if the reason is obvious.</summary>
    public static string? Reason(Release reason) => reason switch
    {
        Release.TimeLimit => T("The set time is over.", "Die eingestellte Zeit ist um."),
        Release.TrialExpired => T("The trial is over. The hotkey was not pressed.", "Die Probe ist zu Ende. Das Kürzel wurde nicht gedrückt."),
        Release.SecureDesktop => T("Windows needed the keyboard and mouse.", "Windows brauchte Tastatur und Maus."),
        Release.NothingToLock => T("Nothing is left to lock.", "Es ist nichts mehr zum Sperren ausgewählt."),
        Release.HooksFailed => T("Windows did not allow the lock.", "Windows hat die Sperre nicht zugelassen."),
        _ => null,
    };

    public static string CannotLock => T("Not locked", "Nicht gesperrt");
    public static string Refused(Refusal reason) => reason switch
    {
        Refusal.SetupPending => T("Finish the setup first.", "Schließe zuerst die Einrichtung ab."),
        Refusal.NothingToLock => T("Choose what to lock in the settings.", "Wähle in den Einstellungen aus, was gesperrt wird."),
        _ => T("Choose a hotkey in the settings.", "Wähle in den Einstellungen ein Kürzel."),
    };
}
