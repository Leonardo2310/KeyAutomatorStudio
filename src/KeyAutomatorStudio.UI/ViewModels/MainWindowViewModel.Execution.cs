using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.Infrastructure.Windows;
using KeyAutomatorStudio.UI.Services;

namespace KeyAutomatorStudio.UI.ViewModels;

public sealed partial class MacroEditorViewModel
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanEdit))]
    private bool locked;
    public bool CanEdit => !Locked;
}

public sealed record RunPreview(MacroEditorViewModel Document, MacroDefinition Macro,
    MacroExecutionOptions Options, AutomationTarget? Window)
{
    public string Destination => Window == null ? "Global · aplicación activa" :
        "Ventana específica · " + Window.Label;
    public string Schedule
    {
        get
        {
            var repeat = Options.Cycles switch { 1 => "Una vez", null => "Repetición indefinida", var n => $"{n} ciclos" };
            var interval = Options.Cycles == 1 ? "Sin intervalo" : Options.CyclePeriod is { } period
                ? $"Cada {EditorTime.Format(period,1)} s" : $"Espera de {EditorTime.Format(Options.BetweenCycles,1)} s entre ciclos";
            return $"{repeat}   ·   {interval}   ·   Cuenta regresiva de {EditorTime.Format(Options.Countdown,1)} s";
        }
    }

    public string Warning => Window == null
        ? "Las entradas se enviarán a la aplicación activa, incluso si cambias de ventana."
        : Options.FocusLoss == FocusLossPolicy.Pause
            ? "Al perder el foco se soltarán las entradas. La secuencia continuará cuando vuelvas a la ventana."
            : "Activa el destino durante la cuenta regresiva. Si pierde el foco, se cancelará la ejecución.";
}

public partial class MainWindowViewModel
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Confirming))]
    private RunPreview? previewRun;
    public bool Confirming => PreviewRun != null;
    [ObservableProperty] private RunPreview? runCard;
    public bool CanNavigate => Idle || EditorRunning;
    [ObservableProperty] private string activeName = "";
    [ObservableProperty] private string activeDestination = "";
    [ObservableProperty] private string executionLabel = "";
    [ObservableProperty] private string executionTiming = "";
    [ObservableProperty] private string cycleLabel = "";
    [ObservableProperty] private string elapsedLabel = "";
    [ObservableProperty] private MacroExecutionState phase;

    partial void OnPhaseChanged(MacroExecutionState value) => OnPropertyChanged(nameof(State));
    partial void OnEditorRunningChanged(bool value) => OnPropertyChanged(nameof(CanNavigate));

    private RunPreview? Prepare()
    {
        if (Busy || !Library.Contains(Editor)) return null;
        if (Editor.SpecificWindow && !WindowPicker.ValidateSelection())
        {
            Fail(WindowPicker.Notice.Length > 0 ? WindowPicker.Notice : "Selecciona una ventana de destino.");
            return null;
        }
        Editor.Validate();
        if (!Editor.Valid) { Fail(Editor.Validation); return null; }
        return new(Editor, Editor.Definition, Editor.Options(), Editor.SpecificWindow ? Target : null);
    }

    [RelayCommand]
    private void ReviewExecution()
    {
        if (Confirming || Prepare() is not { } review) return;
        Error = false;
        Phase = MacroExecutionState.Idle;
        Status = "Revisa el destino antes de iniciar";
        RunCard = PreviewRun = review;
        review.Document.Locked = true;
    }

    [RelayCommand]
    private void CancelReview()
    {
        if (PreviewRun is not { } review) return;
        review.Document.Locked = false;
        RunCard = PreviewRun = null;
        Status = "Inicio cancelado";
    }

    // The engine can report thousands of events per second. Only the UI sampling loop
    // touches observable properties and it never queues one dispatcher job per event.
    private sealed class LatestProgress : IProgress<MacroProgress>
    {
        public sealed record Sample(MacroProgress Value, long Stamp);
        public volatile Sample? Latest;
        public void Report(MacroProgress value) => Latest = new(value, Stopwatch.GetTimestamp());
    }

    private static string Duration(TimeSpan value) =>
        $"{(long)value.TotalHours:00}:{value.Minutes:00}:{value.Seconds:00}";

    private async Task<MacroExecutionResult> RunWithStatusAsync(MacroDefinition macro, MacroExecutionOptions options,
        string destination, CancellationToken token, AutomationTarget? window = null,
        Func<InputEvent,bool>? surface = null, MacroEditorViewModel? document = null)
    {
        var progress = new LatestProgress();
        ActiveName = macro.Name;
        ActiveDestination = destination;
        Phase = MacroExecutionState.Idle;
        ExecutionLabel = "Preparando";
        CycleLabel = "Ciclo 1";
        ElapsedLabel = "00:00:00";
        ExecutionTiming = "";
        MacroRunning = true;
        var duration = document?.Length.TotalSeconds ?? 0;
        var run = _session.RunAsync(macro,options,Hotkey,progress,token,surface,window);
        while (!run.IsCompleted)
        {
            ElapsedLabel = Duration(_elapsed.Elapsed);
            if (progress.Latest is { } sample)
            {
                var p = sample.Value;
                var elapsed = p.ActiveElapsed + (p.State == MacroExecutionState.Paused
                    ? TimeSpan.Zero : Stopwatch.GetElapsedTime(sample.Stamp));
                var left = Math.Max(0,(p.NextDeadline-elapsed).TotalSeconds);
                var wait = left >= 10 ? $"{Math.Ceiling(left):0} s" : $"{left:0.0} s";
                CycleLabel = options.Cycles is int total ? $"Ciclo {p.Cycle} de {total}" : $"Ciclo {p.Cycle}";
                Phase = p.State;
                ExecutionLabel = p.State switch
                {
                    MacroExecutionState.Countdown => "Cuenta regresiva",
                    MacroExecutionState.Waiting => "Entre ciclos",
                    MacroExecutionState.Paused => "En pausa",
                    MacroExecutionState.Cancelled => "Cancelada",
                    MacroExecutionState.Completed => "Completada",
                    MacroExecutionState.Failed => "Error",
                    _ => "Ejecutando"
                };
                ExecutionTiming = p.State switch
                {
                    MacroExecutionState.Countdown => $"Inicio en {wait}",
                    MacroExecutionState.Waiting => $"Siguiente ciclo en {wait}",
                    MacroExecutionState.Paused => $"Vuelve al destino · quedan {wait}",
                    _ when p.EventsSent == p.EventsPerCycle => $"Fin del ciclo en {wait}",
                    _ => $"Siguiente acción en {wait}"
                };
                if (document != null && Page==2 && Editor==document)
                    document.Seek(p.State == MacroExecutionState.Running
                        ? Math.Clamp((elapsed-p.CycleStart).TotalSeconds,0,duration) : -1);
            }
            await Task.WhenAny(run,Task.Delay(125));
        }
        var result = await run;
        Phase = result.State;
        ExecutionLabel = result.State switch
        {
            MacroExecutionState.Completed => "Completada",
            MacroExecutionState.Cancelled => "Cancelada",
            _ => "Error"
        };
        ExecutionTiming = "";
        ElapsedLabel = Duration(_elapsed.Elapsed);
        return result;
    }
}
