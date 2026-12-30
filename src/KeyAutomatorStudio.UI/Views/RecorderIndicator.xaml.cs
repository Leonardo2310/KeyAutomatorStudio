using System.Windows;
using KeyAutomatorStudio.UI.ViewModels;
namespace KeyAutomatorStudio.UI.Views;

public partial class RecorderIndicator : Window
{
    public RecorderIndicator()
    {
        InitializeComponent();
        Left = SystemParameters.WorkArea.Left + 20;
        Top = SystemParameters.WorkArea.Top + 20;
        Closed += (_, _) => { if (DataContext is RecorderViewModel { Active: true } vm) vm.Cancel(); };
    }
}
