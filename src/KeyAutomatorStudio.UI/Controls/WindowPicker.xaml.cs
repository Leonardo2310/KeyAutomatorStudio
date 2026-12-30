using System.Windows.Controls;
using System.Windows.Input;

namespace KeyAutomatorStudio.UI.Controls;

public partial class WindowPicker : UserControl
{
    public WindowPicker() => InitializeComponent();

    private void FocusFilter(object sender, EventArgs e) => Filter.Focus();

    private void MenuKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        Toggle.IsChecked = false;
        Toggle.Focus();
        e.Handled = true;
    }
}
