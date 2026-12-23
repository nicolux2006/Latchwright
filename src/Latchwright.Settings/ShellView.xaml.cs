using Latchwright.Core.Ipc;
using Latchwright.Settings.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Latchwright.Settings;

/// <summary>Navigation and pages.</summary>
public sealed partial class ShellView : UserControl, IStateView
{
    PipeState? _state;

    public string CurrentPage { get; private set; }

    public ShellView(string page)
    {
        InitializeComponent();
        CurrentPage = page;
        Nav.SelectedItem = Nav.MenuItems.Concat(Nav.FooterMenuItems).Cast<NavigationViewItem>().First(i => (string)i.Tag == page);
    }

    void OnSelected(NavigationView sender, NavigationViewSelectionChangedEventArgs e)
    {
        if (e.SelectedItem is not NavigationViewItem { Tag: string page }) return;
        CurrentPage = page;
        UserControl view = page switch
        {
            "lock" => new LockPage(),
            "hotkey" => new HotkeyPage(),
            "updates" => new UpdatesPage(),
            "general" => new GeneralPage(),
            "info" => new InfoPage(),
            _ => new OverviewPage(),
        };
        Scroller.Content = view;
        Scroller.ChangeView(null, 0, null, true);
        if (_state is not null) ((IStateView)view).Apply(_state);
    }

    public void Apply(PipeState state)
    {
        _state = state;
        (Scroller.Content as IStateView)?.Apply(state);
    }
}
