using Latchwright.Core.Locking;
using Xunit;

namespace Latchwright.Core.Tests;

public class HotkeyTextTests
{
    [Theory]
    [InlineData(7u, 'L', "Ctrl+Alt+Shift+L", "Strg + Alt + Umschalt + L")]
    [InlineData(8u, 0x20u, "Win+Space", "Win + Leertaste")]
    [InlineData(0u, 0x7Au, "F11", "F11")]
    [InlineData(2u, 0xBAu, "Ctrl+Ü", "Strg + Ü")]
    [InlineData(2u, 0xC1u, "Ctrl+Key 193", "Strg + Taste 193")]
    public void Names(uint modifiers, uint key, string english, string german)
    {
        static string? Layout(uint k) => k == 0xBA ? "Ü" : null;
        Assert.Equal(english, HotkeyText.Format(new(modifiers, key), false, Layout));
        Assert.Equal(german, HotkeyText.Format(new(modifiers, key), true, Layout));
    }
}
