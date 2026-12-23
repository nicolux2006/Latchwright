using Latchwright.Core.Ipc;
using Latchwright.Core.Locking;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Latchwright.Settings;

/// <summary>First setup in five steps. Every step is saved when it is left; the hotkeys by their trial.</summary>
public sealed partial class SetupView : UserControl, IStateView
{
    const int HotkeyStep = 1, LockStep = 2, TryStep = 3;
    readonly bool _firstTime;
    PipeState _state;
    int _step;

    public SetupView(PipeState state)
    {
        InitializeComponent();
        _state = state;
        _firstTime = !state.Settings.SetupDone;
        Keyboard.IsOn = state.Settings.Lock.Keyboard;
        Mouse.IsOn = state.Settings.Lock.Mouse;
        Autostart.IsOn = _firstTime || state.Autostart;
        AutoUpdate.IsOn = state.Settings.AutoUpdate;
        Show(0);
        // Otherwise it would be "Skip", and Enter would end the setup.
        Loaded += (_, _) => NextButton.Focus(FocusState.Programmatic);
    }

    public void Apply(PipeState state)
    {
        _state = state;
        Editor.Apply(state);
        ShowTrial();
    }

    LockOptions Options => _state.Settings.Lock with { Keyboard = Keyboard.IsOn, Mouse = Mouse.IsOn };

    void Show(int step)
    {
        _step = step;
        for (var i = 0; i < Steps.Children.Count; i++) Steps.Children[i].Visibility = Ui.Show(i == step);
        var last = step == Steps.Children.Count - 1;
        StepText.Text = S.StepOf(step + 1, Steps.Children.Count);
        NextButton.Content = last ? S.Finish : S.Next;
        BackButton.IsEnabled = step > 0;
        SkipButton.Visibility = Ui.Show(!last);
        ShowTrial();
        Scroller.ChangeView(null, 0, null, true);
    }

    bool IsProven => _state.Settings.ProvenHotkey == (Editor.UnlockHotkey ?? Editor.LockHotkey) && _state.Settings.Hotkey == Editor.LockHotkey;

    void ShowTrial()
    {
        NothingBar.IsOpen = !Options.LocksAnything;
        TryKeys.Show(Editor.UnlockHotkey ?? Editor.LockHotkey);
        TryButton.IsEnabled = _state.State == LockState.Free && Options.LocksAnything && Editor.IsUsable;
        var result = IsProven ? TrialResult.Succeeded : _state.Trial;
        TryBar.Message = S.Trial(result) ?? "";
        TryBar.IsOpen = TryBar.Message.Length > 0;
        TryBar.Severity = result switch { TrialResult.Succeeded => InfoBarSeverity.Success, TrialResult.Running => InfoBarSeverity.Informational, _ => InfoBarSeverity.Error };
        DoneTrial.Visibility = Ui.Show(!IsProven);
        var saved = _state.Settings.Hotkey;
        DoneTrial.Text = Editor.LockHotkey == saved && Editor.UnlockHotkey == _state.Settings.UnlockHotkey ? S.DoneTrial : S.DoneNotSaved(saved);
    }

    void OnChanged(object sender, RoutedEventArgs e) { if (_state is not null) ShowTrial(); }

    void OnNext(object sender, RoutedEventArgs e)
    {
        if (_step == HotkeyStep && !Editor.IsUsable) return;
        if (_step == LockStep) SaveLock();
        if (_step < Steps.Children.Count - 1) { Show(_step + 1); return; }
        AgentLink.Send(new PipeRequest { Command = PipeCommand.SetGeneral, General = new(_state.Settings.Language, _state.Settings.Theme, AutoUpdate.IsOn) });
        if (Autostart.IsOn != _state.Autostart) AgentLink.Send(new PipeRequest { Command = PipeCommand.SetAutostart, Flag = Autostart.IsOn });
        AgentLink.Send(PipeCommand.FinishSetup);
    }

    void SaveLock()
    {
        var s = _state.Settings;
        if (Options != s.Lock) AgentLink.Send(new PipeRequest { Command = PipeCommand.SetLock, Lock = new(Options, s.AutoRelease, s.ShowMessages, s.Hint, s.Sound) });
    }

    void OnBack(object sender, RoutedEventArgs e) => Show(_step - 1);

    /// <summary>First time: take the defaults. Later: leave everything as it is.</summary>
    void OnSkip(object sender, RoutedEventArgs e)
    {
        if (_firstTime) AgentLink.Send(new PipeRequest { Command = PipeCommand.SetAutostart, Flag = true });
        AgentLink.Send(PipeCommand.FinishSetup);
    }

    void OnTry(object sender, RoutedEventArgs e)
    {
        // The button is disabled during the trial; without this the focus would jump to "Skip".
        NextButton.Focus(FocusState.Programmatic);
        Editor.Try();
    }
}
