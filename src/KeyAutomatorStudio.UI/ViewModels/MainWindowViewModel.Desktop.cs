using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.Infrastructure.Storage;

namespace KeyAutomatorStudio.UI.ViewModels;

public enum TrayState { Idle, Running, Recording, Error }

public partial class MainWindowViewModel
{
    private IStoragePaths? _paths;
    private LocalLog? _log;
    private TaskCompletionSource? _idle;
    [ObservableProperty] private bool minimizeToTray;
    [ObservableProperty] private bool closeToTray;
    [ObservableProperty] private bool macroRunning;
    [ObservableProperty] private bool trayAvailable;
    [ObservableProperty] private string dataLocation = "";
    public bool TrayNoticeSeen { get; set; }

    public TrayState State => Recorder.Active ? TrayState.Recording : MacroRunning ? TrayState.Running :
        Error ? TrayState.Error : TrayState.Idle;
    public string StateText => State switch
    {
        TrayState.Running when Phase == MacroExecutionState.Paused => "En pausa · esperando destino",
        TrayState.Running => "Ejecutando macro",
        TrayState.Recording when Recorder.Paused => "Grabación en pausa",
        TrayState.Recording when !Recorder.Recording => "Preparando grabación",
        TrayState.Recording => "Grabando",
        TrayState.Error => "Error",
        _ => "Inactivo"
    };

    partial void OnErrorChanged(bool value) => OnPropertyChanged(nameof(State));
    partial void OnMacroRunningChanged(bool value) => OnPropertyChanged(nameof(State));
    partial void OnBusyChanged(bool value)
    {
        UpdateWindowPickers();
        if (value) _idle = new(TaskCreationOptions.RunContinuationsAsynchronously);
        else _idle?.TrySetResult();
        OnPropertyChanged(nameof(Idle));
        OnPropertyChanged(nameof(CanNavigate));
    }

    public bool ShouldHide(bool closing) => TrayAvailable && (closing ? CloseToTray : MinimizeToTray);

    public void SetStorageLocation(IStoragePaths paths, LocalLog log, bool writable)
    {
        _paths = paths;
        _log = log;
        DataLocation = (paths.Portable ? "Portable" : "Estándar") +
            (writable ? "" : " · Sin permiso de escritura") + Environment.NewLine + paths.Root;
    }

    [RelayCommand]
    private void OpenDiagnostics()
    {
        if (_paths == null) return;
        try
        {
            Directory.CreateDirectory(_paths.Diagnostics);
            Process.Start(new ProcessStartInfo(_paths.Diagnostics) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e) { StorageFailure(e.Message); }
    }

    private void StorageFailure(string message)
    {
        _log?.Write(StudioEvent.StorageFailed);
        Fail(message);
    }

    public async Task DrainAsync()
    {
        Stop();
        if (_idle != null) await _idle.Task;
        if (Recorder.ConvertCommand.ExecutionTask is { IsCompleted: false } conversion) await conversion;
        await _writer.WaitAsync();
        _writer.Release();
    }
}
