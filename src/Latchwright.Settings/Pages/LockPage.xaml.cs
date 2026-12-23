using Latchwright.Core.Ipc;
using Latchwright.Core.Locking;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Latchwright.Settings.Pages;

public sealed partial class LockPage : UserControl, IStateView
{
    static readonly int[] Minutes = [1, 2, 5, 10, 15, 30, 60, 120];
    LockPreferences? _saved;
    bool _applying;

    public LockPage()
    {
        InitializeComponent();
        _applying = true;
        AutoRelease.Items.Add(Item(null));
        foreach (var m in Minutes) AutoRelease.Items.Add(Item(m));
        _applying = false;
    }

    static ComboBoxItem Item(int? minutes) => new() { Content = minutes is { } m ? S.Minutes(m) : S.Never, Tag = minutes };

    public void Apply(PipeState s)
    {
        _applying = true;
        var o = s.Settings.Lock;
        _saved = new(o, s.Settings.AutoRelease, s.Settings.ShowMessages, s.Settings.Hint, s.Settings.Sound);
        NothingBar.IsOpen = !o.LocksAnything;
        (Keyboard.IsOn, MediaKeys.IsOn, Mouse.IsOn, Movement.IsOn, Clicks.IsOn, Scrolling.IsOn, AllowOthers.IsOn) = (o.Keyboard, o.MediaKeys, o.Mouse, o.Movement, o.Clicks, o.Scrolling, o.AllowOtherPrograms);
        MediaKeysCard.IsEnabled = o.Keyboard;
        MovementCard.IsEnabled = ClicksCard.IsEnabled = ScrollingCard.IsEnabled = o.Mouse;
        (ShowMessages.IsOn, Hint.IsOn, Sound.IsOn) = (_saved.ShowMessages, _saved.Hint, _saved.Sound);
        var item = AutoRelease.Items.Cast<ComboBoxItem>().FirstOrDefault(i => i.Tag as int? == _saved.AutoRelease);
        // A time written into the settings file by hand.
        if (item is null) AutoRelease.Items.Add(item = Item(_saved.AutoRelease));
        AutoRelease.SelectedItem = item;
        _applying = false;
    }

    void OnChanged(object sender, RoutedEventArgs e) => Save();
    void OnChoice(object sender, SelectionChangedEventArgs e) => Save();

    void Save()
    {
        if (_applying || _saved is null) return;
        var options = new LockOptions
        {
            Keyboard = Keyboard.IsOn, MediaKeys = MediaKeys.IsOn, Mouse = Mouse.IsOn, Movement = Movement.IsOn,
            Clicks = Clicks.IsOn, Scrolling = Scrolling.IsOn, AllowOtherPrograms = AllowOthers.IsOn,
        };
        var now = new LockPreferences(options, (AutoRelease.SelectedItem as ComboBoxItem)?.Tag as int?, ShowMessages.IsOn, Hint.IsOn, Sound.IsOn);
        if (now != _saved) AgentLink.Send(new PipeRequest { Command = PipeCommand.SetLock, Lock = _saved = now });
    }
}
