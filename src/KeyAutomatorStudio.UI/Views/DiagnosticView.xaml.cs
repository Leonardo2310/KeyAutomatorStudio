using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.UI.Services;
using KeyAutomatorStudio.UI.ViewModels;

namespace KeyAutomatorStudio.UI.Views;

public partial class DiagnosticView : UserControl, IDiagnosticSurface
{
    private MainWindowViewModel Model => (MainWindowViewModel)DataContext;
    public DiagnosticView() => InitializeComponent();

    public bool Confirm(string name, string stop) => MessageBox.Show(Window.GetWindow(this),
        $"¿Ejecutar «{name}» con entradas reales en esta zona?\n\nInicio en 3 segundos. No cambies de ventana.\nParada: {stop} o el botón Detener.",
        "Confirmar prueba", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    public (int X, int Y) Prepare()
    {
        Target.BringIntoView();
        Target.UpdateLayout();
        if (!Target.Focus()) throw new InvalidOperationException("No se pudo enfocar la zona de prueba.");
        var p = Target.PointToScreen(new Point(Target.ActualWidth/2, Target.ActualHeight/2));
        return ((int)p.X, (int)p.Y);
    }

    public bool Allows(InputEvent input) => Dispatcher.Invoke(() =>
    {
        if (!IsVisible || !Target.IsKeyboardFocused || !Window.GetWindow(this).IsActive) return false;
        if (input.Input?.Kind != InputKind.MouseButton && input.Kind != InputEventKind.Move) return true;
        var point = input.Absolute ? Target.PointFromScreen(new(input.DeltaX,input.DeltaY)) : Mouse.GetPosition(Target);
        var area = new Rect(0,0,Target.ActualWidth,Target.ActualHeight);
        area.Inflate(-25,-25);
        return area.Contains(point) && (input.Absolute || Target.IsMouseOver);
    });

    private void Lost(object sender, KeyboardFocusChangedEventArgs e) { if (!Model.EditorRunning) Model.Stop(); }
    private void KeyEvent(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (!e.IsRepeat) Model.Log($"{(e.IsDown ? "↓" : "↑")}  {key}");
        e.Handled = true;
    }
    private void ButtonEvent(object sender, MouseButtonEventArgs e)
    {
        Target.Focus();
        Model.Log($"{(e.ButtonState == MouseButtonState.Pressed ? "↓" : "↑")}  Mouse · {e.ChangedButton}");
        e.Handled = true;
    }
    private void Move(object sender, MouseEventArgs e)
    {
        var p = Target.PointToScreen(e.GetPosition(Target));
        Coordinates.Text = $"X {p.X:0}    Y {p.Y:0}";
    }
    private void Wheel(object sender, MouseWheelEventArgs e)
    {
        Model.Log($"Rueda vertical · {e.Delta}");
        e.Handled = true;
    }
    public void HorizontalWheel(short delta)
    {
        if (Target.IsMouseOver) Model.Log($"Rueda horizontal · {delta}");
    }
}
