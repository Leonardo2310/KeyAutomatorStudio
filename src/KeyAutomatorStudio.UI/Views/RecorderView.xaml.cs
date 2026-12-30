using System.Windows;
using System.Windows.Controls;
using KeyAutomatorStudio.UI.ViewModels;

namespace KeyAutomatorStudio.UI.Views;

public partial class RecorderView : UserControl
{
    public RecorderView() => InitializeComponent();

    private async void Start(object sender, RoutedEventArgs e)
    {
        var vm = (RecorderViewModel)DataContext;
        if (vm.Target == null) { vm.Status = "Elige primero una ventana."; return; }
        if (MessageBox.Show(Window.GetWindow(this), $"¿Grabar en «{vm.Target.Label}»? Activa esa ventana durante la cuenta regresiva.\n\nNo introduzcas contraseñas ni datos confidenciales. La nueva grabación sustituye cualquier sesión anterior sin convertir.",
            "Confirmar grabación", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
            await vm.StartAsync();
    }
}
