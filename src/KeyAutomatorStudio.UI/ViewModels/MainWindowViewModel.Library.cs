using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.Infrastructure.Windows;
using KeyAutomatorStudio.Infrastructure.Storage;
using KeyAutomatorStudio.UI.Services;

namespace KeyAutomatorStudio.UI.ViewModels;

public interface IEditorConsent
{
    bool Confirm(string name, string target, TimeSpan delay, string stop);
}

public partial class MainWindowViewModel
{
    public ObservableCollection<MacroEditorViewModel> Library { get; } = [];
    [ObservableProperty] private MacroEditorViewModel editor = null!;
    public WindowPickerViewModel WindowPicker { get; }
    public AutomationTarget? Target { get => WindowPicker.Selected; set => WindowPicker.Selected = value; }
    [ObservableProperty] private bool editorRunning;

    private sealed class SessionCompiler(WindowsInputSession session) : IMacroCompiler
    {
        public CompiledMacro Compile(MacroDefinition macro) => session.CreateCompiler().Compile(macro);
    }

    private MacroEditorViewModel Add(MacroDefinition definition)
    {
        var document = new MacroEditorViewModel(definition,new SessionCompiler(_session));
        document.Countdown=DefaultCountdown.ToString();
        Library.Add(document);
        return document;
    }

    private void InitializeLibrary()
    {
        foreach (var example in MacroSamples.Create()) Add(example);
        Library[1].Spacing = "60";
        Library[1].Interval = 1;
        Library[1].Repeat = 2;
        Library[1].DestinationIndex = (int)DestinationMode.Global;
        Library[4].Timeline = true;
        Editor = Library[0];
    }

    [RelayCommand] public void OpenMacro(MacroEditorViewModel document)
    {
        if (!CanNavigate) return;
        Editor = document;
        Page = 2;
    }

    [RelayCommand] public void CreateMacro() => OpenMacro(Add(MacroSamples.Empty($"Macro {Library.Count+1}")));

    [RelayCommand] public void DuplicateMacro(MacroEditorViewModel document)
    {
        var copy = Add(document.Definition with { Name=document.Name+" · copia" });
        copy.Description=document.Description;
        copy.Category=document.Category;
        copy.Tags=document.Tags;
        copy.Favorite=document.Favorite;
        copy.Cycles = document.Cycles;
        copy.Spacing = document.Spacing;
        copy.Interval = document.Interval;
        copy.Repeat = document.Repeat;
        copy.Countdown = document.Countdown;
        copy.DestinationIndex = document.DestinationIndex;
        copy.FocusPolicyIndex = document.FocusPolicyIndex;
        copy.Timeline = document.Timeline;
    }

    [RelayCommand] public void DeleteMacro(MacroEditorViewModel document)
    {
        if (!CanNavigate || document.Locked) return;
        Library.Remove(document);
        if (Editor == document)
        {
            Editor = Library.FirstOrDefault() ?? new MacroEditorViewModel(MacroSamples.Empty("Sin título"),new SessionCompiler(_session));
            if (Library.Count == 0) Page = 0;
        }
    }

    partial void OnEditorChanged(MacroEditorViewModel? oldValue, MacroEditorViewModel newValue)
    {
        if (oldValue != null) oldValue.PropertyChanged -= EditorDestinationChanged;
        newValue.PropertyChanged += EditorDestinationChanged;
        UpdateWindowPickers();
    }

    private void EditorDestinationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Editor.SpecificWindow)) UpdateWindowPickers();
    }

    private void UpdateWindowPickers()
    {
        WindowPicker.SetActive(Page == 2 && Editor.SpecificWindow && (Idle || EditorRunning && Editor.CanEdit));
        Recorder.WindowPicker.SetActive(Idle && Page == 3);
    }

    public void RefreshWindows()
    {
        WindowPicker.Refresh();
        Recorder.WindowPicker.Refresh();
    }

    private void WindowsChanged()
    {
        WindowPicker.WindowsChanged();
        Recorder.WindowPicker.WindowsChanged();
    }

    private void TargetChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(WindowPicker.Selected)) return;
        OnPropertyChanged(nameof(Target));
        if (Target != null && Status == WindowPickerViewModel.MissingWindow)
        {
            Status = "Destino seleccionado";
            Error = false;
        }
        if (PreviewRun is not { Window: { } prior } review) return;
        if (Target != null && prior.SameIdentity(Target))
            RunCard = PreviewRun = review with { Window = Target };
        else CancelReview();
    }

    [RelayCommand] private async Task ExecuteEditorAsync(IEditorConsent? consent)
    {
        var request = Prepare();
        if (request == null) { CancelReview(); return; }
        var document = request.Document;
        if (consent == null)
        {
            if (PreviewRun == null || PreviewRun != request)
            {
                CancelReview();
                Fail("Revisa la configuración antes de iniciar.");
                return;
            }
        }
        else if (!consent.Confirm(document.Name,request.Destination,request.Options.Countdown,Shortcut)) return;

        RunCard = request;
        PreviewRun = null;
        document.Locked = true;
        EditorRunning = true;
        var operation = Start();
        try
        {
            var result = await RunWithStatusAsync(request.Macro,request.Options,request.Destination,
                operation.Token,request.Window,document:document);
            if (result.State == MacroExecutionState.Completed) Status = $"Completada · {result.CompletedCycles} ciclos";
            else if (result.State == MacroExecutionState.Cancelled) Status = $"Cancelada · {request.Macro.Name}";
            else
            {
                _log?.Write(StudioEvent.ExecutionFailed);
                Fail(result.Error?.Message ?? "No se pudo completar la ejecución.");
            }
        }
        catch (Win32Exception e) { _log?.Write(StudioEvent.HotkeyFailed); Fail($"No se pudo registrar {Shortcut} · {e.Message}"); }
        catch (Exception e) { _log?.Write(StudioEvent.ExecutionFailed); Fail(e.Message); }
        finally
        {
            document.Seek(-1);
            document.Locked = false;
            RunCard = null;
            EditorRunning = false;
            await FinishAsync();
        }
    }
}
