using System.Windows;
using System.Windows.Controls;

namespace KeyAutomatorStudio.UI.Views;

public partial class DevicesView : UserControl
{
    public DevicesView() => InitializeComponent();
    private void ArrangeMaps(object sender, SizeChangedEventArgs e)
    {
        bool stacked = Maps.ActualWidth < Math.Max(920, Keyboard.MinWidth + 315);
        Grid.SetRow(MouseCard, stacked ? 1 : 0);
        Grid.SetColumn(MouseCard, stacked ? 0 : 1);
        MouseCard.Margin = stacked ? new Thickness(0,16,0,0) : new Thickness(16,0,0,0);
        MouseCard.Width = stacked ? double.NaN : 223;
    }
}
