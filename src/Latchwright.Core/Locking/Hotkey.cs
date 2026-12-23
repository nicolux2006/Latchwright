using System.Text.Json.Serialization;

namespace Latchwright.Core.Locking;

/// <summary>Modifiers and virtual key code as RegisterHotKey expects them.</summary>
public sealed record Hotkey(uint Modifiers, uint Key)
{
    public const uint Alt = 1, Control = 2, Shift = 4, Windows = 8;
    const uint F1 = 0x70, F24 = 0x87;

    /// <summary>Ctrl+Alt+Shift+L</summary>
    public static Hotkey Default { get; } = new(Control | Alt | Shift, 'L');

    [JsonIgnore] public bool IsFunctionKey => Key is >= F1 and <= F24;

    /// <summary>The modifier a key stands for, 0 for every other key.</summary>
    public static uint ModifierOf(uint key) => key switch
    {
        0x10 or 0xA0 or 0xA1 => Shift,
        0x11 or 0xA2 or 0xA3 => Control,
        0x12 or 0xA4 or 0xA5 => Alt,
        0x5B or 0x5C => Windows,
        _ => 0,
    };
}

public enum HotkeyVerdict
{
    Ok,
    /// <summary>No modifier, no normal key, or a lock key such as Caps Lock.</summary>
    Incomplete,
    /// <summary>Windows never hands this combination to a program.</summary>
    Reserved,
    /// <summary>Allowed after a warning: many programs use it.</summary>
    Common,
    /// <summary>Allowed after a warning: it types a character, for example AltGr+Q.</summary>
    Types,
}

public static class HotkeyCheck
{
    const uint A = Hotkey.Alt, C = Hotkey.Control, S = Hotkey.Shift, W = Hotkey.Windows;
    const uint Tab = 0x09, Enter = 0x0D, Escape = 0x1B, Space = 0x20, Delete = 0x2E, F1 = 0x70, F4 = 0x73, F5 = 0x74, F11 = 0x7A, F12 = 0x7B;
    static readonly uint[] LockKeys = [0x14, 0x90, 0x91];
    static readonly HashSet<Hotkey> Reserved = [new(C | A, Delete), new(W, 'L'), new(C | S, Escape), new(0, F12)];
    static readonly HashSet<Hotkey> Common =
    [
        .. "ACFNOPSTVWXYZ".Select(k => new Hotkey(C, k)), new(C | S, 'T'), new(C | S, 'N'), new(C | S, 'V'), new(C, Tab), new(C | S, Tab), new(C, Enter), new(C, Escape), new(C, F4),
        new(A, F4), new(A, Tab), new(A | S, Tab), new(A, Escape), new(A, Space), new(A, Enter),
        .. "ADEGHIKMPQRSVWXZ".Select(k => new Hotkey(W, k)), new(W | S, 'S'), new(W, Tab), new(W, Space),
        new(0, F1), new(0, F5), new(0, F11),
    ];

    /// <param name="types">Whether the combination enters a character with the current keyboard layout.</param>
    public static HotkeyVerdict Check(Hotkey hotkey, Func<Hotkey, bool> types)
    {
        if (hotkey.Key is 0 or >= 0xFF || hotkey.Modifiers > 15 || Hotkey.ModifierOf(hotkey.Key) != 0 || LockKeys.Contains(hotkey.Key)) return HotkeyVerdict.Incomplete;
        // Mouse buttons have key codes as well.
        if (hotkey.Key < 0x08 && hotkey.Key != 0x03) return HotkeyVerdict.Incomplete;
        if (hotkey.Modifiers == 0 && !hotkey.IsFunctionKey) return HotkeyVerdict.Incomplete;
        if (Reserved.Contains(hotkey)) return HotkeyVerdict.Reserved;
        if (Common.Contains(hotkey)) return HotkeyVerdict.Common;
        return types(hotkey) ? HotkeyVerdict.Types : HotkeyVerdict.Ok;
    }

    public static bool IsUsable(Hotkey? hotkey) => hotkey is not null && Check(hotkey, _ => false) is HotkeyVerdict.Ok or HotkeyVerdict.Common;
}
