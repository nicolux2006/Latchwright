using Latchwright.Core.Ipc;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Latchwright.Settings.Pages;

public sealed partial class GeneralPage : UserControl, IStateView
{
    GeneralSettings? _general;
    bool _autostart, _applying;

    public GeneralPage() => InitializeComponent();

    public void Apply(PipeState s)
    {
        _applying = true;
        _general = new(s.Settings.Language, s.Settings.Theme, s.Settings.AutoUpdate);
        Autostart.IsOn = _autostart = s.Autostart;
        ThemeBox.SelectedIndex = _general.Theme switch { "light" => 1, "dark" => 2, _ => 0 };
        LanguageBox.SelectedIndex = _general.Language switch { "de" => 1, "en" => 2, _ => 0 };
        _applying = false;
    }

    void OnAutostart(object sender, RoutedEventArgs e)
    {
        if (!_applying && Autostart.IsOn != _autostart) AgentLink.Send(new PipeRequest { Command = PipeCommand.SetAutostart, Flag = Autostart.IsOn });
    }

    static string? Choice(ComboBox box) => (box.SelectedItem as ComboBoxItem)?.Tag as string;

    void OnChoice(object sender, SelectionChangedEventArgs e)
    {
        if (_applying || _general is null) return;
        var g = _general with { Language = Choice(LanguageBox), Theme = Choice(ThemeBox) };
        if (g != _general) AgentLink.Send(new PipeRequest { Command = PipeCommand.SetGeneral, General = _general = g });
    }
}
