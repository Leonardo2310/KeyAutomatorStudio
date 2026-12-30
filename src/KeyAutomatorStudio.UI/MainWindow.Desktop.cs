using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using KeyAutomatorStudio.Infrastructure.Storage;
using KeyAutomatorStudio.Infrastructure.Windows;
using KeyAutomatorStudio.UI.ViewModels;

namespace KeyAutomatorStudio.UI;

public partial class MainWindow
{
    private NotificationIcon? _tray;
    private DesktopGuard? _guard;
    private readonly DispatcherTimer _guardTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private bool _exit;
    private bool _hiding;
    private WindowState _previousState;

    private void InitializeDesktop(MainWindowViewModel model)
    {
        _tray = new(_source!.Handle);
        _guard = new(_source.Handle);
        _guardTimer.Tick += (_, _) =>
        {
            if (model.Busy && !_guard.IsCurrent()) Interrupt(model);
        };
        _guardTimer.Start();
        UpdateTray(model);
    }

    private void Interrupt(MainWindowViewModel model)
    {
        if (!model.Busy) return;
        model.Stop();
        _session?.Cancel();
        _log.Write(StudioEvent.SessionInterrupted);
    }

    private void UpdateTray(MainWindowViewModel model)
    {
        if (_tray == null) return;
        try
        {
            string icon = model.State == TrayState.Idle ? "Studio" : model.State.ToString();
            _tray.Update(icon, model.StateText, name => Application.GetResourceStream(
                new Uri($"pack://application:,,,/KeyAutomatorStudio;component/Assets/{name}.ico")).Stream);
            model.TrayAvailable = _tray.Available;
        }
        catch (Exception) { model.TrayAvailable = false; }
        if (!model.TrayAvailable)
        {
            _log.Write(StudioEvent.TrayFailed);
            if (!IsVisible && IsLoaded) RestoreWindow();
        }
    }

    private void DesktopMessage(int message, nint reason, nint value, MainWindowViewModel model)
    {
        if (DesktopGuard.Interrupted(message, reason)) Interrupt(model);
        if (_tray == null || _closing) return;
        if (_tray.ExplorerRestarted(message)) UpdateTray(model);
        if (message != NotificationIcon.Callback || reason != 1) return;
        if (value == 0x203) Dispatcher.BeginInvoke(RestoreWindow);
        if (value != 0x205) return;
        switch (_tray.Menu(model.StateText, model.MacroRunning, model.Recorder.Active))
        {
            case TrayAction.Restore: RestoreWindow(); break;
            case TrayAction.StopMacro: if (model.MacroRunning) model.Stop(); break;
            case TrayAction.StopRecording: model.Recorder.Stop(); break;
            case TrayAction.Exit: Dispatcher.BeginInvoke(ExitStudio); break;
        }
    }

    private void ExitStudio()
    {
        if (_closing) return;
        _exit = true;
        if (!IsVisible || WindowState == WindowState.Minimized) RestoreWindow();
        Close();
    }

    internal void RestoreWindow()
    {
        if (_closing || _source == null) return;
        Show();
        if (WindowState == WindowState.Minimized) WindowState = _previousState;
        Activate();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState != WindowState.Minimized) _previousState = WindowState;
        else if (!_closing && DataContext is MainWindowViewModel model && model.ShouldHide(false))
            HideToTray(model);
    }

    private void HideToTray(MainWindowViewModel model)
    {
        if (_hiding) return;
        _hiding = true;
        try
        {
            if (!model.TrayNoticeSeen)
            {
                MessageBox.Show(this, "KeyAutomatorStudio seguirá activo en la bandeja del sistema. Haz doble clic en el icono para volver o elige Salir para cerrarlo por completo.",
                    "Continuar en la bandeja", MessageBoxButton.OK, MessageBoxImage.Information);
                model.TrayNoticeSeen = true;
            }
            if (model.TrayAvailable && !_closing) Hide();
        }
        finally { _hiding = false; }
    }

    private void DisposeDesktop()
    {
        _guardTimer.Stop();
        _guard?.Dispose();
        _tray?.Dispose();
        _tray = null;
    }
}
