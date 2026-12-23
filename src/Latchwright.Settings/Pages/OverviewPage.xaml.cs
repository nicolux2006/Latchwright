using Latchwright.Core.Ipc;
using Latchwright.Core.Locking;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Latchwright.Settings.Pages;

public sealed partial class OverviewPage : UserControl, IStateView
{
    const string LockedGlyph = "\uE72E", FreeGlyph = "\uE785", WarningGlyph = "\uE7BA";

    public OverviewPage()
    {
        InitializeComponent();
        EmergencyKeys.Show(HotkeyKeys.Emergency);
    }

    public void Apply(PipeState s)
    {
        var locked = s.State == LockState.Locked;
        // Only announce real changes to screen readers.
        if (Status.Text != S.Status(s)) Status.Text = S.Status(s);
        Detail.Text = S.LockedParts(s.Settings.Lock);
        Symbol.Glyph = s.Leaky ? WarningGlyph : locked ? LockedGlyph : FreeGlyph;
        NothingBar.IsOpen = !s.Settings.Lock.LocksAnything;
        TakenBar.IsOpen = s.Taken is not null;
        TakenBar.Message = s.Taken is { } taken ? S.TakenBy(taken) : "";
        UntestedBar.IsOpen = s.Settings.ProvenHotkey != s.Settings.EffectiveUnlock;
        LockButton.IsEnabled = s.State is LockState.Free or LockState.Draining && s.Settings.Lock.LocksAnything;
        UnlockKeys.Show(s.Settings.EffectiveUnlock);
    }

    void OnLock(object sender, RoutedEventArgs e) => AgentLink.Send(PipeCommand.LockNow);
}
