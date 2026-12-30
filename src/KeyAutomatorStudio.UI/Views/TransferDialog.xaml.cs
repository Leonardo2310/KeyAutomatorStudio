using System.Windows;
using Microsoft.Win32;

namespace KeyAutomatorStudio.UI.Views;

public partial class TransferDialog : Window
{
    private readonly bool _import;
    public string[] Files { get; private set; } = [];
    public TransferDialog(bool import, int count = 0)
    {
        InitializeComponent();
        _import = import;
        Title = Heading.Text = import ? "Importar macros" : "Exportar macros";
        Accept.Content = import ? "Importar" : "Exportar";
        Info.Text = import ? "Elige uno o varios archivos. Se validarán antes de importar. Ninguna macro se ejecutará y podrás decidir qué hacer con los duplicados."
            : $"Se incluirán {count} macros con sus pistas, etiquetas e intervalos. El archivo no incluye ventanas de destino. Revisa los datos antes de compartirlos.";
    }
    private void Browse(object sender, RoutedEventArgs e)
    {
        FileDialog dialog = _import ? new OpenFileDialog { Multiselect = true } :
            new SaveFileDialog { FileName = "macros.json", OverwritePrompt = true };
        dialog.Filter = "JSON (*.json)|*.json";
        if (dialog.ShowDialog(this) != true) return;
        Files = dialog.FileNames;
        Paths.Text = string.Join(Environment.NewLine, Files);
        Accept.IsEnabled = true;
    }
    private void Confirm(object sender, RoutedEventArgs e) => DialogResult = true;
}
