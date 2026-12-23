namespace Latchwright.Core.Locking;

public static class HotkeyText
{
    /// <param name="layoutName">What the current keyboard layout prints on a key, or null.</param>
    /// <returns>One text per key, modifiers first.</returns>
    public static IReadOnlyList<string> Keys(Hotkey hotkey, bool german, Func<uint, string?> layoutName)
    {
        var keys = new List<string>();
        if ((hotkey.Modifiers & Hotkey.Windows) != 0) keys.Add("Win");
        if ((hotkey.Modifiers & Hotkey.Control) != 0) keys.Add(german ? "Strg" : "Ctrl");
        if ((hotkey.Modifiers & Hotkey.Alt) != 0) keys.Add("Alt");
        if ((hotkey.Modifiers & Hotkey.Shift) != 0) keys.Add(german ? "Umschalt" : "Shift");
        if (hotkey.Key != 0 && Hotkey.ModifierOf(hotkey.Key) == 0) keys.Add(Name(hotkey.Key, german, layoutName));
        return keys;
    }

    public static string Format(Hotkey hotkey, bool german, Func<uint, string?> layoutName) => string.Join(german ? " + " : "+", Keys(hotkey, german, layoutName));

    static string Name(uint key, bool german, Func<uint, string?> layoutName) => key switch
    {
        >= 'A' and <= 'Z' or >= '0' and <= '9' => ((char)key).ToString(),
        >= 0x70 and <= 0x87 => $"F{key - 0x6F}",
        >= 0x60 and <= 0x69 => $"Num {key - 0x60}",
        0x03 => german ? "Untbr" : "Break",
        0x08 => german ? "Rücktaste" : "Backspace",
        0x09 => "Tab",
        0x0D => german ? "Eingabe" : "Enter",
        0x13 => "Pause",
        0x1B => "Esc",
        0x20 => german ? "Leertaste" : "Space",
        0x21 => german ? "Bild auf" : "Page Up",
        0x22 => german ? "Bild ab" : "Page Down",
        0x23 => german ? "Ende" : "End",
        0x24 => german ? "Pos1" : "Home",
        0x25 => "←", 0x26 => "↑", 0x27 => "→", 0x28 => "↓",
        0x2C => german ? "Druck" : "Print Screen",
        0x2D => german ? "Einfg" : "Insert",
        0x2E => german ? "Entf" : "Delete",
        0x6A => "Num *", 0x6B => "Num +", 0x6D => "Num -", 0x6E => german ? "Num ," : "Num .", 0x6F => "Num /",
        _ => layoutName(key) is { Length: > 0 } name ? name : (german ? "Taste " : "Key ") + key,
    };
}
