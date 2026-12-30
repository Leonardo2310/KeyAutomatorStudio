using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KeyAutomatorStudio.UI.ViewModels;

namespace KeyAutomatorStudio.UI.Views;

public partial class MacroEditorView : UserControl
{
    private MainWindowViewModel Model => (MainWindowViewModel)DataContext;
    public MacroEditorView() => InitializeComponent();

    private void Arrange(object sender,SizeChangedEventArgs e)
    {
        bool stacked = e.NewSize.Width < 870;
        Grid.SetRow(Inspector,stacked ? 1 : 0);
        Grid.SetColumn(Inspector,stacked ? 0 : 1);
        Inspector.Width = stacked ? double.NaN : 312;
        Inspector.Margin = stacked ? new Thickness(0,14,0,0) : new Thickness(14,0,0,0);
    }

    private void ShowPicker(object sender,RoutedEventArgs e)
    {
        Picker.IsExpanded = true;
        Picker.UpdateLayout();
        Picker.BringIntoView();
    }

    private void PickRow(object sender, MouseButtonEventArgs e)
    {
        var row = (ActionRow)((Border)sender).DataContext;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) row.Marked = !row.Marked;
        Model.Editor.Select(row);
        Focus();
    }

    private void Shortcut(object sender, KeyEventArgs e)
    {
        if (!Model.Editor.CanEdit || Keyboard.FocusedElement is TextBox or ComboBox) return;
        var editor = Model.Editor;
        ICommand? command = Keyboard.Modifiers == ModifierKeys.Control ? e.Key switch
        {
            Key.C => editor.CopyCommand, Key.V => editor.PasteCommand, Key.D => editor.DuplicateCommand,
            Key.Z => editor.UndoCommand, Key.Y => editor.RedoCommand, Key.A => editor.SelectAllCommand,
            Key.N => editor.NewActionCommand, _ => null
        } : e.Key == Key.Delete ? editor.DeleteCommand : null;
        if (command == null) return;
        command.Execute(null);
        e.Handled = true;
    }

    private void ShowReview(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && DataContext is MainWindowViewModel { Confirming: true })
            Dispatcher.InvokeAsync(() => ((FrameworkElement)sender).BringIntoView(),
                System.Windows.Threading.DispatcherPriority.Loaded);
    }
}
