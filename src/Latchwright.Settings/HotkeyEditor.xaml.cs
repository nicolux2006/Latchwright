using Latchwright.Core.Ipc;
using Latchwright.Core.Locking;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Latchwright.Settings;

/// <summary>Chooses the hotkeys. They are saved by the agent, and only after they released a trial.</summary>
public sealed partial class HotkeyEditor : UserControl, IStateView
{
    Hotkey _savedLock = Hotkey.Default;
    Hotkey? _savedUnlock;
    TrialResult _shown;
    bool _applying, _loaded;

    /// <summary>In the setup the trial has a page of its own.</summary>
    public bool TrialHere { get; set; } = true;
    public Hotkey LockHotkey => LockBox.Value;
    public Hotkey? UnlockHotkey => Separate.IsOn && UnlockBox.Value != LockBox.Value ? UnlockBox.Value : null;
    public bool IsUsable => new[] { LockHotkey, UnlockHotkey ?? LockHotkey }.All(HotkeyCheck.IsUsable);

    public HotkeyEditor()
    {
        InitializeComponent();
        LockBox.Label = S.LockHotkey;
        UnlockBox.Label = S.UnlockHotkey;
        LockBox.Changed += Show;
        UnlockBox.Changed += Show;
    }

    public void Apply(PipeState s)
    {
        var isNew = !_loaded || s.Settings.Hotkey != _savedLock || s.Settings.UnlockHotkey != _savedUnlock;
        (_savedLock, _savedUnlock, _loaded) = (s.Settings.Hotkey, s.Settings.UnlockHotkey, true);
        if (isNew) Reset();
        _shown = s.Trial;
        TryButton.IsEnabled = s.State == LockState.Free;
        Show();
    }

    void Reset()
    {
        _applying = true;
        LockBox.Value = _savedLock;
        Separate.IsOn = _savedUnlock is not null;
        UnlockBox.Value = _savedUnlock ?? _savedLock;
        _applying = false;
    }

    bool IsChanged => LockHotkey != _savedLock || UnlockHotkey != _savedUnlock;

    void Show()
    {
        UnlockCard.Visibility = Ui.Show(Separate.IsOn);
        // The more serious of both.
        var verdicts = new[] { LockHotkey, UnlockHotkey ?? LockHotkey }.Select(h => (Hotkey: h, Verdict: HotkeyCheck.Check(h, KeyboardLayout.Types))).ToList();
        var worst = verdicts.Find(v => v.Verdict is HotkeyVerdict.Incomplete or HotkeyVerdict.Reserved);
        if (worst.Hotkey is null) worst = verdicts.Find(v => v.Verdict != HotkeyVerdict.Ok);
        VerdictBar.IsOpen = worst.Hotkey is not null;
        if (worst.Hotkey is { } hotkey)
        {
            VerdictBar.Severity = IsUsable ? InfoBarSeverity.Warning : InfoBarSeverity.Error;
            VerdictBar.Message = S.Verdict(worst.Verdict, hotkey);
        }
        TryPanel.Visibility = Ui.Show(TrialHere && IsChanged && IsUsable);
        var result = TrialHere && !(IsChanged && _shown == TrialResult.Succeeded) ? S.Trial(_shown) : null;
        ResultBar.IsOpen = result is not null;
        ResultBar.Message = result ?? "";
        ResultBar.Severity = _shown switch { TrialResult.Succeeded => InfoBarSeverity.Success, TrialResult.Running => InfoBarSeverity.Informational, _ => InfoBarSeverity.Error };
    }

    void OnSeparate(object sender, RoutedEventArgs e) { if (!_applying) Show(); }

    void OnDiscard(object sender, RoutedEventArgs e)
    {
        Reset();
        Show();
    }

    void OnTry(object sender, RoutedEventArgs e) => Try();

    public void Try() => AgentLink.Send(new PipeRequest { Command = PipeCommand.TryHotkeys, Hotkey = LockHotkey, UnlockHotkey = UnlockHotkey });
}
