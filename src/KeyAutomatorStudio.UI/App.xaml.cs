using System.Windows;
using KeyAutomatorStudio.Infrastructure.Storage;
using KeyAutomatorStudio.Infrastructure.Windows;

namespace KeyAutomatorStudio.UI;

public partial class App : Application
{
    private StudioInstance? _instance;
    private LocalLog? _log;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            _instance = new StudioInstance();
            if (!_instance.IsPrimary) { Shutdown(); return; }
            var paths = new LocalPaths();
            _log = new(paths);
            _log.Write(StudioEvent.Startup);
            AppDomain.CurrentDomain.UnhandledException += Unhandled;
            DispatcherUnhandledException += (_, _) => _log.Write(StudioEvent.UnhandledError);
            var main = new MainWindow(paths, _log);
            MainWindow = main;
            main.Show();
            _instance.Listen(() =>
            {
                if (!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(main.RestoreWindow);
            });
        }
        catch (Exception error)
        {
            _log?.Write(StudioEvent.InitializationFailed);
            MessageBox.Show(error.Message, "No se pudo iniciar KeyAutomatorStudio", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private void Unhandled(object sender, UnhandledExceptionEventArgs e) => _log?.Write(StudioEvent.UnhandledError);

    protected override void OnExit(ExitEventArgs e)
    {
        AppDomain.CurrentDomain.UnhandledException -= Unhandled;
        _log?.Write(StudioEvent.Shutdown);
        _instance?.Dispose();
        base.OnExit(e);
    }
}
