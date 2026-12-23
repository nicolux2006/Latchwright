using Latchwright.Core.Ipc;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Latchwright.Settings.Pages;

public sealed partial class UpdatesPage : UserControl, IStateView
{
    GeneralSettings? _general;
    bool _applying;

    public UpdatesPage() => InitializeComponent();

    public void Apply(PipeState s)
    {
        _applying = true;
        _general = new(s.Settings.Language, s.Settings.Theme, s.Settings.AutoUpdate);
        AutoUpdate.IsOn = s.Settings.AutoUpdate;
        UpdateCard.Description = S.UpdateState(s);
        Check.IsEnabled = s.Update is not (UpdatePhase.Checking or UpdatePhase.Installing);
        Install.Visibility = Ui.Show(s.Update is UpdatePhase.Ready or UpdatePhase.RolledBack or UpdatePhase.LowBattery);
        Install.Content = s.Update == UpdatePhase.RolledBack ? S.TryAgain : S.InstallNow;
        _applying = false;
    }

    void OnChanged(object sender, RoutedEventArgs e)
    {
        if (_applying || _general is null || AutoUpdate.IsOn == _general.AutoUpdate) return;
        AgentLink.Send(new PipeRequest { Command = PipeCommand.SetGeneral, General = _general = _general with { AutoUpdate = AutoUpdate.IsOn } });
    }

    void OnCheck(object sender, RoutedEventArgs e) => AgentLink.Send(PipeCommand.CheckUpdate);
    void OnInstall(object sender, RoutedEventArgs e) => AgentLink.Send(PipeCommand.InstallUpdate);
}
