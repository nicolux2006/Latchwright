using Latchwright.Core.Ipc;
using Microsoft.UI.Xaml.Controls;

namespace Latchwright.Settings.Pages;

public sealed partial class HotkeyPage : UserControl, IStateView
{
    public HotkeyPage()
    {
        InitializeComponent();
        EmergencyKeys.Show(HotkeyKeys.Emergency);
    }

    public void Apply(PipeState state) => Editor.Apply(state);
}
