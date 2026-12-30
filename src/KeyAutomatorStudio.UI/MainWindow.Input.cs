using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using KeyAutomatorStudio.Infrastructure.Windows;
using KeyAutomatorStudio.Infrastructure.Storage;
using KeyAutomatorStudio.UI.ViewModels;

namespace KeyAutomatorStudio.UI;

public partial class MainWindow : IWindowMessages
{
    private WindowsInputSession? _session;
    private HwndSource? _source;
    private bool _closing;
    private event Action<int, nint, nint>? NativeMessage;
    nint IWindowMessages.Handle => _source?.Handle ?? 0;
    bool IWindowMessages.CheckAccess() => Dispatcher.CheckAccess() &&
        SynchronizationContext.Current is System.Windows.Threading.DispatcherSynchronizationContext;
    event Action<int, nint, nint> IWindowMessages.Message
    {
        add => NativeMessage += value;
        remove => NativeMessage -= value;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _source = (HwndSource)PresentationSource.FromVisual(this);
        _source.AddHook(Forward);
        try
        {
            _session = new WindowsInputSession(this);
            var model = new MainWindowViewModel(_session, new WindowsDisplayService());
            DataContext = model;
            model.PropertyChanged += PresentationChanged;
            Activated += (_, _) =>
            {
                model.Board.Refresh();
                model.RefreshWindows();
            };
            Deactivated += (_, _) => { if (!model.EditorRunning && !model.Recorder.Active) model.Stop(); };
            InitializeDesktop(model);
            InitializeStorage(model);
        }
        catch (Win32Exception error)
        {
            _log.Write(StudioEvent.InitializationFailed);
            MessageBox.Show(this, error.Message, "Raw Input no disponible", MessageBoxButton.OK, MessageBoxImage.Warning);
            Dispatcher.BeginInvoke(ExitStudio);
        }
    }

    private void PresentationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.Page)) Pages.ScrollToTop();
        if (e.PropertyName == nameof(MainWindowViewModel.State)) UpdateTray((MainWindowViewModel)DataContext);
        if (e.PropertyName != nameof(MainWindowViewModel.Light)) return;
        var theme = ((MainWindowViewModel)DataContext).Light ? "Light" : "Dark";
        Application.Current.Resources.MergedDictionaries[0] = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/KeyAutomatorStudio;component/Resources/{theme}.xaml")
        };
    }

    private nint Forward(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == 0xFF && StopButton.IsMouseOver && _session?.Devices.CapturingMouse == true)
            return 0;
        if (message == 0x020E) Diagnostics.HorizontalWheel((short)(wParam >> 16));
        if (DataContext is MainWindowViewModel model)
        {
            if (message == 0x007E) model.RefreshHardware();
            DesktopMessage(message, wParam, lParam, model);
        }
        NativeMessage?.Invoke(message, wParam, lParam);
        return 0; // Leave default WM_INPUT processing to WPF.
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || _session is null) return;
        e.Cancel = true;
        if (_closing) return;
        if (!_exit && DataContext is MainWindowViewModel trayModel && trayModel.ShouldHide(true))
        {
            HideToTray(trayModel);
            return;
        }
        _closing = true;
        IsEnabled = false;
        if (DataContext is MainWindowViewModel model)
        {
            if (!await CloseStorageAsync(model))
            {
                _closing = false;
                _exit = false;
                IsEnabled = true;
                return;
            }
            model.PropertyChanged -= PresentationChanged;
            model.Dispose();
        }
        DisposeDesktop();
        try { await _session.DisposeAsync(); }
        catch (Exception error)
        {
            _log.Write(StudioEvent.CleanupFailed);
            MessageBox.Show(this, error.Message, "Error al cerrar la sesión de entrada");
        }
        _session = null;
        _source?.RemoveHook(Forward);
        await Dispatcher.InvokeAsync(Close, System.Windows.Threading.DispatcherPriority.Background);
    }
}
