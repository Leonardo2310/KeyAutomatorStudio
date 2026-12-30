using System.Windows;
using System.Windows.Threading;
using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.Infrastructure.Storage;
using KeyAutomatorStudio.UI.ViewModels;
using KeyAutomatorStudio.UI.Views;

namespace KeyAutomatorStudio.UI;

public partial class MainWindow
{
    private JsonStorage _store = null!;
    private readonly LocalLog _log;
    private readonly IStoragePaths _paths;
    private bool _writable;
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromMilliseconds(125) };
    private RecorderIndicator? _indicator;
    private bool _storageLoaded;
    private bool _saving;

    private void InitializeStorage(MainWindowViewModel model)
    {
        try { LocalPaths.VerifyWriteAccess(_paths); _writable = true; }
        catch (Exception)
        {
            _log.Write(StudioEvent.StorageFailed);
            model.Status = "Sin acceso de escritura. Los cambios solo se podrán exportar a otra carpeta.";
            model.Error = true;
        }
        _store = new(_paths) { ReadOnly = !_writable };
        model.SetStorageLocation(_paths, _log, _writable);
        model.Recorder.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(RecorderViewModel.Active)) return;
            if (model.Recorder.Active)
            {
                _indicator = new RecorderIndicator { DataContext = model.Recorder };
                _indicator.Show();
                _previewTimer.Start();
            }
            else
            {
                _previewTimer.Stop();
                if (_indicator?.IsVisible == true) _indicator.Close();
                _indicator = null;
            }
        };
        _previewTimer.Tick += (_, _) => model.Recorder.Tick();
        try
        {
            if (_store.LoadSettings() is { } s)
            {
                model.ApplySettings(s);
                if (s.Window is { } w)
                {
                    var scale = System.Windows.Media.VisualTreeHelper.GetDpi(this);
                    var monitor = model.Monitors.FirstOrDefault(m => w.Left * scale.DpiScaleX >= m.Bounds.X &&
                        (w.Left + 120) * scale.DpiScaleX <= m.Bounds.X + m.Bounds.Width &&
                        w.Top * scale.DpiScaleY >= m.Bounds.Y && (w.Top + 60) * scale.DpiScaleY <= m.Bounds.Y + m.Bounds.Height);
                    if (monitor != null)
                        Loaded += (_, _) =>
                        {
                            Width = Math.Min(w.Width, monitor.Bounds.Width / scale.DpiScaleX);
                            Height = Math.Min(w.Height, monitor.Bounds.Height / scale.DpiScaleY);
                            Left = Math.Min(w.Left, (monitor.Bounds.X + monitor.Bounds.Width) / scale.DpiScaleX - Width);
                            Top = Math.Min(w.Top, (monitor.Bounds.Y + monitor.Bounds.Height) / scale.DpiScaleY - Height);
                        };
                }
            }
        }
        catch (Exception e) { _log.Write(StudioEvent.StorageFailed); model.Status = e.Message; model.Error = true; }
        try
        {
            model.AttachStorage(_store, () => MessageBox.Show(this, "Hay una sesión sin guardar. ¿Recuperarla? Si eliges No se descartará.",
                "Recuperar biblioteca", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes) == MessageBoxResult.Yes, _writable);
            _storageLoaded = _writable;
            if (_store.Warning != null) { _log.Write(StudioEvent.StorageFailed); model.Status = _store.Warning; }
        }
        catch (Exception e) { _log.Write(StudioEvent.StorageFailed); model.Status = "Biblioteca protegida · " + e.Message; model.Error = true; }
        _saveTimer.Tick += async (_, _) =>
        {
            if (_saving || _closing || model.Busy || !_storageLoaded || !model.Unsaved) return;
            _saving = true;
            try { await model.FlushAsync(!model.Autosave); }
            finally { _saving = false; }
        };
        _saveTimer.Start();
    }

    private async Task<bool> CloseStorageAsync(MainWindowViewModel model)
    {
        await model.DrainAsync();
        if (model.Recorder.Stopped &&
            MessageBox.Show(this, "Hay una grabación en memoria. ¿Cerrar y descartarla?",
                "Grabación sin guardar", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return false;
        if (!_storageLoaded && model.Unsaved &&
            MessageBox.Show(this, "La biblioteca no se pudo cargar. Puedes volver y exportar tus cambios. ¿Cerrar sin guardar?",
                "Biblioteca protegida", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return false;
        if (model.Library.Any(d => d.DraftPending) &&
            MessageBox.Show(this, "Hay cambios de acción sin aplicar. ¿Descartar esos borradores?",
            "Borradores", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return false;
        try
        {
            if (_storageLoaded && model.Unsaved)
            {
                var choice = model.Autosave ? MessageBoxResult.Yes : MessageBox.Show(this, "¿Guardar los cambios de la biblioteca?",
                    "Mis macros", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                if (choice == MessageBoxResult.Cancel) return false;
                if (choice == MessageBoxResult.Yes && !await model.FlushAsync())
                {
                    if (MessageBox.Show(this, model.Status + "\n¿Cerrar sin guardar?", "Error", MessageBoxButton.YesNo,
                        MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return false;
                }
                else if (choice == MessageBoxResult.No) await model.DiscardRecoveryAsync();
            }
            var r = RestoreBounds;
            if (_writable) _store.SaveSettings(model.Settings(new(r.Left, r.Top, r.Width, r.Height)));
        }
        catch (Exception e)
        {
            _log.Write(StudioEvent.StorageFailed);
            if (MessageBox.Show(this, e.Message + "\n¿Cerrar sin guardar?", "Error", MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return false;
        }
        _saveTimer.Stop();
        _previewTimer.Stop();
        return true;
    }
}
