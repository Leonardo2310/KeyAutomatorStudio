using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.Infrastructure.Windows;

namespace KeyAutomatorStudio.UI.ViewModels;

public sealed partial class RecorderViewModel(WindowsInputSession windows, Action<MacroDefinition> open) : ObservableObject
{
    private readonly IRecordingSession<AutomationTarget> session = windows;
    [ObservableProperty] private bool keyboard = true;
    [ObservableProperty] private bool buttons = true;
    [ObservableProperty] private bool movement;
    [ObservableProperty] private bool wheel = true;
    [ObservableProperty] private bool absolute = true;
    [ObservableProperty] private bool logical;
    [ObservableProperty] private int precision = 1;
    [ObservableProperty] private int countdown = 5;
    public WindowPickerViewModel WindowPicker { get; } = new(windows);
    public AutomationTarget? Target { get => WindowPicker.Selected; set => WindowPicker.Selected = value; }
    [ObservableProperty] private string status = "Listo para grabar";
    [ObservableProperty] private string clock = "00:00:00";
    [ObservableProperty] private int count;
    [ObservableProperty] private bool active;
    [ObservableProperty] private bool recording;
    [ObservableProperty] private bool paused;
    [ObservableProperty] private bool stopped;
    [ObservableProperty] private string[] preview = [];
    [ObservableProperty] private bool converting;
    [ObservableProperty] private MacroDefinition? converted;
    public bool Idle => !Active && !Converting;
    public bool HasMacro => Converted != null && !Active;
    public string[] Levels { get; } = ["Original", "Equilibrada · 12 ms", "Compacta · 32 ms"];
    public int[] Seconds { get; } = Enumerable.Range(0, 61).ToArray();

    private IInputRecorder? _buffer;
    private CancellationTokenSource? _delay;
    private int _savedPrecision;

    partial void OnActiveChanged(bool value) => OnPropertyChanged(nameof(Idle));
    partial void OnConvertingChanged(bool value) => OnPropertyChanged(nameof(Idle));
    partial void OnConvertedChanged(MacroDefinition? value) => OnPropertyChanged(nameof(HasMacro));

    public RecordingOptions Options() => new(Keyboard, Buttons, Movement, Wheel, Absolute, Precision, Countdown, Logical);
    public void Configure(RecordingOptions options)
    {
        Keyboard = options.Keyboard; Buttons = options.Buttons; Movement = options.Movement; Wheel = options.Wheel;
        Absolute = options.Absolute; Precision = options.Precision; Countdown = options.Countdown; Logical = options.Logical;
    }

    public async Task StartAsync(bool resume = false)
    {
        if (Target == null) { Status = "Selecciona una ventana."; return; }
        if (resume ? !Paused : !Idle) return;
        if (!resume && !WindowPicker.ValidateSelection()) { Status = WindowPicker.Notice; return; }
        try
        {
            if (!resume)
            {
                var next = session.PrepareRecording(Target, Options());
                _buffer = next;
                _savedPrecision = Precision;
                Converted = null;
                Stopped = false;
                ResetPreview();
            }
            Paused = false;
            Active = true;
            using var delay = new CancellationTokenSource();
            _delay = delay;
            if (Countdown == 0)
            {
                Status = "Activa el destino en los próximos 10 s para iniciar sin cuenta regresiva.";
                for (int i = 0; i < 100 && !session.RecordingTargetActive; i++)
                    await Task.Delay(100, delay.Token);
            }
            for (int i = Countdown; i > 0; i--)
            {
                Status = $"Activa el destino · {i} s";
                await Task.Delay(1000, delay.Token);
            }
            delay.Token.ThrowIfCancellationRequested();
            session.StartSegment();
            Recording = true;
            Status = "Grabando";
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            if (resume) Paused = true;
            else if (Active) Cancel();
            Status = e.Message;
        }
        finally { _delay = null; }
    }

    [RelayCommand] private async Task ResumeAsync() => await StartAsync(true);

    public void Tick()
    {
        if (!Recording || _buffer == null) return;
        if (!session.CheckRecording())
        {
            Paused = true;
            Recording = false;
            Status = session.RecordingWarning;
        }
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        if (_buffer == null) return;
        Clock = _buffer.Elapsed.ToString(@"hh\:mm\:ss");
        var events = _buffer.Events;
        if (Count == events.Count) return;
        Count = events.Count;
        Preview = Enumerable.Range(0, Math.Min(40, Count)).Select(i => events[Count - i - 1]).Select(e =>
            $"{e.Offset.TotalSeconds,8:0.000} s     {e.Kind,-8}    " +
            (e.Input == null ? $"{e.DeltaX}, {e.DeltaY}" : $"{e.Input.Kind} · 0x{e.Input.Code:X2}")).ToArray();
    }

    [RelayCommand]
    public void Pause()
    {
        if (!Recording) return;
        session.PauseRecording("En pausa");
        Tick();
    }

    [RelayCommand]
    public void Stop()
    {
        if (!Active) return;
        if (!Recording && !Paused && _buffer?.State == RecorderState.Ready) { Cancel(); return; }
        _delay?.Cancel();
        session.EndRecording(false);
        UpdatePreview();
        Active = Recording = Paused = false;
        Stopped = Count > 0;
        Status = Stopped ? "Grabación detenida" : "Sin eventos";
    }

    private void ResetPreview() { Count = 0; Clock = "00:00:00"; Preview = []; }
    [RelayCommand]
    public void Cancel()
    {
        _delay?.Cancel();
        if (Active) session.EndRecording(true);
        _buffer = null;
        Active = Recording = Paused = Stopped = false;
        Converted = null;
        ResetPreview();
        Status = "Grabación descartada";
    }

    [RelayCommand]
    private async Task ConvertAsync()
    {
        if (!Stopped || _buffer == null || Converting) return;
        Converting = true;
        var buffer = _buffer;
        try
        {
            var events = buffer.Events.ToArray();
            var result = await Task.Run(() => RecordingConverter.Convert(events, buffer.Elapsed, _savedPrecision));
            if (buffer != _buffer) return;
            Converted = result.Definition with { Name = $"Grabación {DateTime.Now:yyyy-MM-dd HH-mm-ss}" };
            Status = $"Lista para editar · {result.Incomplete} cierres añadidos · {result.Ignored} eventos incompletos";
        }
        catch (Exception e) { Status = e.Message; }
        finally { Converting = false; }
    }

    [RelayCommand]
    private void Open()
    {
        if (Converted == null || Active) return;
        open(Converted);
        Cancel();
    }
}
