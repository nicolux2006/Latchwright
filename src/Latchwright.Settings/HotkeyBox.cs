using Latchwright.Core.Ipc;
using Latchwright.Core.Locking;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI.Core;

namespace Latchwright.Settings;

/// <summary>Shows a hotkey; after a click it takes the next one that is pressed.</summary>
public sealed partial class HotkeyBox : UserControl
{
    readonly Button _button = new() { MinWidth = 180, MinHeight = 40, Margin = new(0, 4, 0, 4), HorizontalContentAlignment = HorizontalAlignment.Center };
    readonly HotkeyKeys _keys = new();
    Hotkey _value = Hotkey.Default;
    bool _recording;

    public event Action? Changed;
    public string Label { get; set; } = "";

    public HotkeyBox()
    {
        IsTabStop = false;
        Content = _button;
        _button.Click += (_, _) => Record(true);
        _button.LostFocus += (_, _) => Record(false);
        _button.PreviewKeyDown += OnKey;
        Unloaded += (_, _) => Record(false);
        ShowValue();
    }

    public Hotkey Value
    {
        get => _value;
        set { _value = value; if (!_recording) ShowValue(); }
    }

    void ShowValue()
    {
        _keys.Show(_value);
        _button.Content = _keys;
        AutomationProperties.SetName(_button, $"{Label}: {HotkeyKeys.NameOf(_value)}");
    }

    void Record(bool on)
    {
        if (on == _recording) return;
        _recording = on;
        // Otherwise the agent would react to the hotkey that is in use now.
        AgentLink.Send(new PipeRequest { Command = PipeCommand.Recording, Flag = on });
        if (on)
        {
            _button.Content = S.PressHotkey;
            AutomationProperties.SetName(_button, $"{Label}: {S.PressHotkey}");
        }
        else ShowValue();
    }

    void OnKey(object sender, KeyRoutedEventArgs e)
    {
        if (!_recording) return;
        var modifiers = (Down(VirtualKey.Menu) ? Hotkey.Alt : 0) | (Down(VirtualKey.Control) ? Hotkey.Control : 0) | (Down(VirtualKey.Shift) ? Hotkey.Shift : 0)
            | (Down(VirtualKey.LeftWindows) || Down(VirtualKey.RightWindows) ? Hotkey.Windows : 0);
        // Without a modifier Tab still moves on, so the keyboard is never trapped here.
        if (e.Key == VirtualKey.Tab && modifiers is 0 or Hotkey.Shift) return;
        e.Handled = true;
        if (e.Key == VirtualKey.Escape && modifiers == 0) { Record(false); return; }
        var hotkey = new Hotkey(modifiers, (uint)e.Key);
        if (Hotkey.ModifierOf(hotkey.Key) != 0)
        {
            // What is held so far.
            var held = new HotkeyKeys();
            held.Show(new(modifiers | Hotkey.ModifierOf(hotkey.Key), 0));
            _button.Content = held;
            return;
        }
        if (HotkeyCheck.Check(hotkey, KeyboardLayout.Types) == HotkeyVerdict.Incomplete) { _button.Content = S.NeedsModifier; return; }
        _value = hotkey;
        Record(false);
        Changed?.Invoke();
    }

    static bool Down(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);
}
