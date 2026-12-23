using Latchwright.Core.Locking;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Latchwright.Settings;

/// <summary>A hotkey drawn as keys.</summary>
public sealed partial class HotkeyKeys : UserControl
{
    public static readonly Hotkey Emergency = new(Hotkey.Control | Hotkey.Alt, 0x2E);
    Hotkey? _shown;

    public HotkeyKeys() => InitializeComponent();

    public static string NameOf(Hotkey hotkey) => HotkeyText.Format(hotkey, S.German, KeyboardLayout.Name);

    public void Show(Hotkey hotkey)
    {
        if (hotkey == _shown) return;
        _shown = hotkey;
        Keys.Items.Clear();
        foreach (var name in HotkeyText.Keys(hotkey, S.German, KeyboardLayout.Name)) Keys.Items.Add(name);
        AutomationProperties.SetName(this, NameOf(hotkey));
    }
}
