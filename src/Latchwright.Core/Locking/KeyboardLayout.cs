using System.Runtime.InteropServices;

namespace Latchwright.Core.Locking;

/// <summary>What the current keyboard layout of Windows does with a key.</summary>
public static unsafe partial class KeyboardLayout
{
    const uint VirtualKeyToChar = 2, KeepState = 4;
    const int ShiftKey = 0x10, ControlKey = 0x11, AltKey = 0x12;

    /// <summary>The character printed on the key, or null.</summary>
    public static string? Name(uint key) => (MapVirtualKeyW(key, VirtualKeyToChar) & 0xFFFF) is > 0x20 and var c ? char.ToUpperInvariant((char)c).ToString() : null;

    /// <summary>AltGr is Ctrl+Alt for Windows, so such a hotkey may be a character, for example AltGr+Q for @.</summary>
    public static bool Types(Hotkey hotkey)
    {
        const uint altGr = Hotkey.Control | Hotkey.Alt;
        const byte down = 0x80;
        const int size = 256, max = 8;
        if ((hotkey.Modifiers & altGr) != altGr || (hotkey.Modifiers & Hotkey.Windows) != 0) return false;
        var state = stackalloc byte[size];
        new Span<byte>(state, size).Clear();
        state[ControlKey] = state[AltKey] = down;
        if ((hotkey.Modifiers & Hotkey.Shift) != 0) state[ShiftKey] = down;
        var text = stackalloc char[max];
        // Negative for accents that wait for the next letter.
        var length = ToUnicodeEx(hotkey.Key, MapVirtualKeyW(hotkey.Key, 0), state, text, max, KeepState, GetKeyboardLayout(0));
        return length < 0 || (length > 0 && !char.IsControl(text[0]));
    }

    [LibraryImport("user32.dll")]
    private static partial uint MapVirtualKeyW(uint code, uint type);

    [LibraryImport("user32.dll")]
    private static partial nint GetKeyboardLayout(uint thread);

    [LibraryImport("user32.dll")]
    private static partial int ToUnicodeEx(uint key, uint scan, byte* state, char* text, int size, uint flags, nint layout);
}
