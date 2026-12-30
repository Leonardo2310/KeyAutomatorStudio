using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.Infrastructure.Windows;
using KeyAutomatorStudio.Infrastructure.Storage;
using KeyAutomatorStudio.UI.Services;

namespace KeyAutomatorStudio.UI.ViewModels;

public sealed record Section(string Name, string Icon, string Subtitle);

public partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly WindowsInputSession _session;
    private readonly WindowsDisplayService _screens;
    private CancellationTokenSource? _operation;
    private Task _countdown = Task.CompletedTask;
    private readonly Stopwatch _elapsed = Stopwatch.StartNew();
    public KeyboardViewModel Board { get; }
    public RecorderViewModel Recorder { get; }
    public Section[] Sections { get; } = [
        new("Mis macros", "\uE8F1", "Biblioteca local de automatizaciones"),
        new("Dispositivos", "\uE765", "Configura tu teclado y mouse e identifica entradas físicas."),
        new("Editor de macros", "\uE70F", "Pistas y acciones temporizadas"),
        new("Grabador", "\uE7C8", "Grabación de secuencias"),
        new("Diagnóstico", "\uE9D9", "Prueba entradas en una superficie controlada."),
        new("Configuración", "\uE713", "Apariencia, bandeja, almacenamiento y parada de emergencia.")];
    [ObservableProperty] private int page = 1;
    public Section Current => Sections[Math.Max(0, Page)];
    public bool Pending => false;
    partial void OnPageChanged(int value)
    {
        if (!EditorRunning) Stop();
        if (value == 0) RefreshList();
        if (value == 2 && Library.Count == 0) Editor = Add(MacroSamples.Empty("Sin título"));
        UpdateWindowPickers();
        OnPropertyChanged(nameof(Current));
        OnPropertyChanged(nameof(Pending));
    }
    [ObservableProperty] private bool light;
    [ObservableProperty] private bool busy;
    public bool Idle => !Busy;
    [ObservableProperty] private string status = "Listo";
    [ObservableProperty] private bool error;
    [ObservableProperty] private string prompt = "";
    [ObservableProperty] private CaptureDevice[] devices = [];
    [ObservableProperty] private CaptureDevice? device;
    [ObservableProperty] private string[] deviceInfo = [];
    [ObservableProperty] private MonitorInfo[] monitors = [];
    [ObservableProperty] private string[] displayInfo = [];
    [ObservableProperty] private int test;
    public string[] Tests => Diagnostic.Names;
    public ObservableCollection<string> Events { get; } = [];
    public string[] Chords { get; } = ["Ctrl + Shift", "Ctrl + Alt", "Alt + Shift"];
    public string[] Functions { get; } = Enumerable.Range(1,11).Select(n => $"F{n}").ToArray();
    [ObservableProperty] private int chord;
    [ObservableProperty] private int function = 10;
    partial void OnChordChanged(int value) => OnPropertyChanged(nameof(Shortcut));
    partial void OnFunctionChanged(int value) => OnPropertyChanged(nameof(Shortcut));
    public string Shortcut => $"{Chords[Math.Max(0,Chord)]} + {Functions[Math.Max(0,Function)]}";
    public EmergencyHotkey Hotkey => new(Chord switch
    {
        0 => HotkeyModifiers.Control | HotkeyModifiers.Shift,
        1 => HotkeyModifiers.Control | HotkeyModifiers.Alt,
        _ => HotkeyModifiers.Alt | HotkeyModifiers.Shift
    }, (uint)(0x70+Function));

    public MainWindowViewModel(WindowsInputSession session, WindowsDisplayService screens, IKeyboardLayouts? layouts = null)
    {
        _session = session;
        _screens = screens;
        Board = new(layouts ?? session.Layout);
        Recorder = new(session, definition => OpenMacro(Add(definition)));
        WindowPicker = new(session);
        WindowPicker.PropertyChanged += TargetChanged;
        WindowPicker.SelectionLost += () => Fail(WindowPicker.Notice);
        session.WindowsChanged += WindowsChanged;
        Recorder.PropertyChanged += (_,e) =>
        {
            if (e.PropertyName is nameof(Recorder.Active) or nameof(Recorder.Recording) or nameof(Recorder.Paused))
                OnPropertyChanged(nameof(State));
            if (e.PropertyName != nameof(Recorder.Active)) return;
            Busy=Recorder.Active;
            Status=Busy ? "Grabador activo" : "Listo";
        };
        InitializeLibrary();
        WatchLibrary();
        session.Devices.DeviceChanged += DeviceChanged;
        RefreshHardware();
    }

    private void DeviceChanged(nint handle, bool connected)
    {
        if (!connected && Device?.Handle == handle) Stop();
        Status = $"Dispositivo 0x{handle:X} {(connected ? "conectado" : "desconectado")}";
        RefreshHardware();
    }

    [RelayCommand]
    public void RefreshHardware()
    {
        try
        {
            var prior = Device?.Handle;
            Board.Refresh();
            var list = _session.Devices.Enumerate();
            Devices = CaptureDevice.From(list);
            Device = Devices.FirstOrDefault(d => d.Handle == prior) ?? Devices[0];
            DeviceInfo = list.Select(d => $"{d.Kind} · 0x{d.Handle:X}    " +
                (d.Keys.HasValue ? $"{d.Keys} teclas" : d.Buttons.HasValue ? $"{d.Buttons} botones" :
                 $"VID {d.Vendor:X4}  PID {d.Product:X4}  Uso {d.UsagePage}/{d.Usage}") + $"    {d.Path}").ToArray();
            Monitors = _screens.Monitors.ToArray();
            DisplayInfo = Monitors.Select((m,i) => $"Pantalla {i+1} {(m.Bounds.X == 0 && m.Bounds.Y == 0 ? "· Principal" : "")}   " +
                $"{m.Bounds.Width} × {m.Bounds.Height} px   ·   ({m.Bounds.X}, {m.Bounds.Y})   ·   {m.DpiX} × {m.DpiY} DPI").ToArray();
        }
        catch (Exception ex) { Fail(ex.Message); }
    }

    private void Fail(string message) { Status = message; Error = true; }
    [RelayCommand] public void Stop()
    {
        CancelReview();
        if (Recorder.Active) Recorder.Stop();
        _operation?.Cancel();
    }

    private CancellationTokenSource Start()
    {
        Error = false;
        Busy = true;
        _elapsed.Restart();
        return _operation = new();
    }

    private async Task FinishAsync()
    {
        MacroRunning = false;
        _operation?.Cancel();
        await _countdown;
        _countdown = Task.CompletedTask;
        _operation?.Dispose();
        _operation = null;
        Prompt = "";
        Busy = false;
    }

    private async Task Countdown(string message, double seconds, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested && _elapsed.Elapsed.TotalSeconds < seconds)
            {
                Prompt = $"{message} · {Math.Ceiling(seconds - _elapsed.Elapsed.TotalSeconds)} s";
                await Task.Delay(100, token);
            }
            if (!token.IsCancellationRequested) Prompt = "";
        }
        catch (OperationCanceledException) { }
    }

    [RelayCommand]
    private async Task CaptureAsync(string source)
    {
        if (Busy) return;
        var kind = source == "Mouse" ? DeviceKind.Mouse : DeviceKind.Keyboard;
        if (Device != null && !Device.Supports(kind)) { Fail("Elige un dispositivo del tipo solicitado."); return; }
        var operation = Start();
        Status = "Captura activa";
        _countdown = Countdown(kind == DeviceKind.Mouse ? "Pulsa un botón" : "Pulsa una tecla", 10, operation.Token);
        try
        {
            var input = await _session.CaptureNextAsync(TimeSpan.FromSeconds(10), kind,
                cancellationToken: operation.Token, device: Device?.Handle ?? 0);
            Board.Accept(input);
            Status = $"Entrada capturada · {input.Name}";
        }
        catch (OperationCanceledException) { Fail("Captura cancelada"); }
        catch (TimeoutException) { Fail("Tiempo de captura agotado"); }
        catch (Exception ex) { Fail(ex.Message); }
        finally { await FinishAsync(); }
    }

    public void Log(string message)
    {
        Events.Insert(0, $"{_elapsed.Elapsed.TotalSeconds,6:0.000} s    {message}");
        if (Events.Count > 100) Events.RemoveAt(100);
    }

    [RelayCommand]
    private async Task RunAsync(IDiagnosticSurface surface)
    {
        if (Busy || Test < 0 || !surface.Confirm(Tests[Test], Shortcut)) return;
        var operation = Start();
        Events.Clear();
        try
        {
            var point = surface.Prepare();
            var plan = Diagnostic.Create(Test, point.X, point.Y);
            Status = "Preparando prueba";
            if (Test == 7) operation.CancelAfter(TimeSpan.FromSeconds(5));
            var result = await RunWithStatusAsync(plan.Macro, plan.Options, "Diagnóstico · zona de prueba",
                operation.Token, surface:surface.Allows);
            if (result.State == MacroExecutionState.Completed) Status = "Prueba completada";
            else
            {
                if (result.Error!=null) _log?.Write(StudioEvent.ExecutionFailed);
                Fail(result.Error?.Message ?? "Prueba cancelada");
            }
        }
        catch (Win32Exception ex) { _log?.Write(StudioEvent.HotkeyFailed); Fail($"No se pudo registrar {Shortcut} · {ex.Message}"); }
        catch (Exception ex) { _log?.Write(StudioEvent.ExecutionFailed); Fail(ex.Message); }
        finally { Log(Status); await FinishAsync(); }
    }

    public void Dispose()
    {
        Recorder.Cancel();
        Stop();
        Board.Dispose();
        Editor.PropertyChanged -= EditorDestinationChanged;
        _session.WindowsChanged -= WindowsChanged;
        WindowPicker.SetActive(false);
        Recorder.WindowPicker.SetActive(false);
        _session.Devices.DeviceChanged -= DeviceChanged;
    }
}
