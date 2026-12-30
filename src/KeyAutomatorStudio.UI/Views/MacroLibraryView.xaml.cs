using System.Windows;
using System.Windows.Controls;
using KeyAutomatorStudio.UI.ViewModels;

namespace KeyAutomatorStudio.UI.Views;

public partial class MacroLibraryView : UserControl
{
    private MainWindowViewModel Model => (MainWindowViewModel)DataContext;
    public MacroLibraryView() => InitializeComponent();
    private void Delete(object sender, RoutedEventArgs e)
    {
        var document = (MacroEditorViewModel)((Button)sender).DataContext;
        if (MessageBox.Show(Window.GetWindow(this), $"¿Eliminar «{document.Name}» de la biblioteca?",
            "Eliminar macro", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
            Model.DeleteMacroCommand.Execute(document);
    }

    private async void Import(object sender, RoutedEventArgs e)
    {
        var dialog = new TransferDialog(true) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() == true)
            await Model.ImportAsync(dialog.Files, doc => MessageBox.Show(Window.GetWindow(this),
                $"El identificador de «{doc.Definition.Name}» ya existe. ¿Reemplazar?\nSí: reemplazar. No: crear copia. Cancelar: omitir esta macro.",
                "Identificador duplicado", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel)
                switch
            { MessageBoxResult.Yes => DuplicateChoice.Replace, MessageBoxResult.No => DuplicateChoice.Copy, _ => DuplicateChoice.Skip });
    }

    private async void Export(object sender, RoutedEventArgs e)
    {
        var doc = ((Button)sender).DataContext as MacroEditorViewModel;
        var dialog = new TransferDialog(false, doc == null ? Model.Library.Count : 1) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() == true) await Model.ExportAsync(dialog.Files[0], doc);
    }
}
