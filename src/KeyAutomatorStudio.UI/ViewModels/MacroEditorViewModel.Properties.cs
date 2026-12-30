using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.UI.Services;
using static KeyAutomatorStudio.Core.MacroActionKind;

namespace KeyAutomatorStudio.UI.ViewModels;

public sealed partial class MacroEditorViewModel
{
    public MacroActionKind[] Kinds { get; } = Enum.GetValues<MacroActionKind>();
    public IReadOnlyDictionary<MacroActionKind,string> ActionChoices { get; } =
        Enum.GetValues<MacroActionKind>().ToDictionary(kind => kind,EditorTime.ActionName);
    public string[] Units => EditorTime.Units;
    public string[] TimeModes { get; } = ["Inicio absoluto", "Intervalo entre inicios", "Espera tras la anterior"];
    public string[] Repeats { get; } = ["Una vez", "Ciclos finitos", "Indefinida"];
    public string[] Intervals { get; } = ["Espera al terminar", "Periodo entre inicios"];
    public string[] Destinations { get; } = ["Ventana específica", "Global"];
    public string[] FocusPolicies { get; } = ["Cancelar", "Pausar hasta volver"];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SpecificWindow)), NotifyPropertyChangedFor(nameof(DestinationHint))]
    private int destinationIndex;
    [ObservableProperty] private int focusPolicyIndex;
    public bool SpecificWindow => DestinationIndex == (int)DestinationMode.SpecificWindow;
    public string DestinationHint => SpecificWindow
        ? "Activa la ventana durante la cuenta regresiva. Recomendado para texto, combinaciones y mouse."
        : "Las entradas se enviarán a la aplicación activa, incluso si cambias de ventana. Para texto, combinaciones y mouse usa una ventana específica.";
    public string[] IdModes { get; } = ["Scan Code", "Virtual Key"];
    [ObservableProperty] private MacroActionKind kind;
    [ObservableProperty] private int unit;
    [ObservableProperty] private int timeMode;
    [ObservableProperty] private int identification;
    [ObservableProperty] private string startText = "0";
    [ObservableProperty] private string durationText = "50";
    [ObservableProperty] private bool absolute;
    [ObservableProperty] private string x = "0";
    [ObservableProperty] private string y = "0";
    [ObservableProperty] private InputDescriptor[] inputs = [];
    [ObservableProperty] private bool ripple;
    [ObservableProperty] private int repeat;
    [ObservableProperty] private string cycles = "4";
    [ObservableProperty] private int interval;
    [ObservableProperty] private string spacing = "0";
    [ObservableProperty] private string countdown = "5";
    public bool Motion => Kind is MouseMove or MouseScroll;
    public bool HasInputs => !Motion && Kind != Delay;
    public bool Timed => IsTimed(Kind);
    public static bool IsTimed(MacroActionKind kind) => kind is KeyPress or KeyHold or KeyCombination or MouseClick or MouseHold or Delay;
    public string InputText => Inputs.Length == 0 ? "Sin entrada" : string.Join(" + ",Inputs.Select(EditorTime.Describe));
    public string PropertyTitle => Selected == null ? "Nueva acción" : "Propiedades";
    partial void OnInputsChanged(InputDescriptor[] value) => OnPropertyChanged(nameof(InputText));
    partial void OnSelectedChanged(ActionRow? value) => OnPropertyChanged(nameof(PropertyTitle));
    partial void OnKindChanged(MacroActionKind value)
    {
        OnPropertyChanged(nameof(HasInputs));
        OnPropertyChanged(nameof(Motion));
        OnPropertyChanged(nameof(Timed));
    }

    partial void OnUnitChanged(int oldValue, int newValue)
    {
        if (oldValue < 0 || newValue < 0) return;
        try
        {
            var start = EditorTime.Parse(StartText,oldValue);
            var duration = EditorTime.Parse(DurationText,oldValue);
            StartText = EditorTime.Format(start,newValue);
            DurationText = EditorTime.Format(duration,newValue);
        }
        catch (ArgumentException e) { Notice = e.Message; }
    }

    private ActionRow? Previous => Selected == null ? Rows.LastOrDefault() :
        Rows.ElementAtOrDefault(Array.IndexOf(Rows,Selected)-1);
    private TimeSpan Origin(int mode) => mode switch
    {
        1 => Previous?.Action.Start ?? default,
        2 => Previous?.End ?? default,
        _ => default
    };

    partial void OnTimeModeChanged(int oldValue, int newValue)
    {
        try
        {
            var time = Origin(oldValue)+EditorTime.Parse(StartText,Unit)-Origin(newValue);
            StartText = EditorTime.Format(time < TimeSpan.Zero ? TimeSpan.Zero : time,Unit);
            if (time < TimeSpan.Zero) Notice="Esta acción se superpone. La espera propuesta es cero.";
        }
        catch (Exception e) when (e is ArgumentException or OverflowException) { Notice=e.Message; }
    }

    private void LoadDraft(MacroAction action)
    {
        TimeMode = 0;
        Kind = action.Kind;
        StartText = EditorTime.Format(action.Start,Unit);
        DurationText = EditorTime.Format(Timed ? action.Duration : TimeSpan.FromMilliseconds(50),Unit);
        Inputs = action.Inputs?.ToArray() ?? [];
        if (Inputs.Length > 0) Identification = Inputs[0].Kind == InputKind.VirtualKey ? 1 : 0;
        Absolute = action.Absolute;
        X = action.DeltaX.ToString();
        Y = action.DeltaY.ToString();
        Notice = "";
        _dirty = false;
        Validate();
    }

    [RelayCommand] public void NewAction()
    {
        if (Selected != null) Selected.Current = false;
        Selected = null;
        LoadDraft(new(KeyPress,Length,TimeSpan.FromMilliseconds(50)));
    }

    [RelayCommand] private void ClearInputs() => Inputs = [];

    [RelayCommand] public void UseInput(KeyboardViewModel board)
    {
        if (board.Wheel != null)
        {
            Kind = MouseScroll;
            X = board.Wheel == "horizontal" ? "120" : "0";
            Y = board.Wheel == "vertical" ? "120" : "0";
            return;
        }
        var item = board.Selected;
        var capture = board.DisplayedCapture;
        var id = capture?.Input ?? item?.Slot.Id;
        if (id == null) { Notice = "Selecciona una entrada en el mapa."; return; }
        if (id.Kind == InputKind.MouseButton)
        {
            if (Kind is not (MouseClick or MouseHold or MouseDown or MouseUp)) Kind = MouseClick;
        }
        else
        {
            int? code = Identification == 0 ? capture?.ScanCode ??
                (id.Kind == InputKind.ScanCode ? id.Code : item?.Legend.Scan) :
                capture?.VirtualKey ?? (id.Kind == InputKind.VirtualKey ? id.Code : item?.Legend.Vk);
            if (code is null or <= 0 or > 254 || Identification == 0 && (capture?.VirtualKey ?? item?.Legend.Vk) == 19)
            {
                Notice = "Identificador no disponible. Prueba el otro modo.";
                return;
            }
            id = id with { Kind=Identification == 0 ? InputKind.ScanCode : InputKind.VirtualKey,
                Code=code.Value, Extended=id.Extended || item?.Legend.Extended == true };
            if (Kind is not (KeyPress or KeyHold or KeyDown or KeyUp or KeyCombination or KeyRepeat)) Kind = KeyPress;
        }
        Inputs = Kind == KeyCombination ? [..Inputs,id] : [id];
        Notice = "";
    }

    [RelayCommand] public void Apply(string operation)
    {
        if (Track < 0 || Track >= Tracks.Length) return;
        try
        {
            var start = Origin(TimeMode)+EditorTime.Parse(StartText, Unit);
            var duration = Timed ? EditorTime.Parse(DurationText, Unit) : TimeSpan.Zero;
            int dx=0,dy=0;
            if (Motion && (!int.TryParse(X,out dx) || !int.TryParse(Y,out dy)))
                throw new ArgumentException("X e Y deben ser enteros.");
            MacroAction action = new(Kind,start,duration,HasInputs ? Inputs.ToArray() : null,dx,dy)
                { Absolute = Kind == MouseMove && Absolute };
            _ = start + duration;
            if (operation == "apply" && Selected != null) Replace(Selected,action,Track,Ripple);
            else
            {
                var items = Rows.Select(r=>(r.Track,r.Action)).ToList();
                if (operation == "insert" && Selected != null)
                {
                    action = action with { Start = Selected.Action.Start };
                    for (int i=0;i<items.Count;i++)
                        if (items[i].Action.Start >= action.Start)
                            items[i] = (items[i].Track,items[i].Action with { Start=items[i].Action.Start+duration });
                    items.Insert(Array.IndexOf(Rows,Selected),(Track,action));
                }
                else items.Add((Track,action));
                Update(items,action);
            }
        }
        catch (Exception e) when (e is ArgumentException or OverflowException) { Notice=e.Message; }
    }

    partial void OnRepeatChanged(int value) => Validate();
    partial void OnCyclesChanged(string value) => Validate();
    partial void OnCountdownChanged(string value) => Validate();
    partial void OnIntervalChanged(int value) => Validate();
    partial void OnSpacingChanged(string value) => Validate();

    public MacroExecutionOptions Options()
    {
        int? count = 1;
        if (Repeat == 2) count = null;
        if (Repeat == 1)
        {
            if (!int.TryParse(Cycles,out var n) || n < 1) throw new ArgumentException("Indica una cantidad válida de ciclos.");
            count = n;
        }
        var time = Repeat == 0 ? TimeSpan.Zero : EditorTime.Parse(Spacing,1);
        var delay = EditorTime.Parse(Countdown,1);
        if (delay > TimeSpan.FromHours(24)) throw new ArgumentException("La cuenta regresiva admite hasta 24 horas.");
        var options = new MacroExecutionOptions(count,delay,Interval == 0 ? time : default)
            { CyclePeriod = Interval == 1 && Repeat != 0 ? time : null,
              Destination = (DestinationMode)DestinationIndex, FocusLoss = (FocusLossPolicy)FocusPolicyIndex };
        if (count == null && time == TimeSpan.Zero && Length == TimeSpan.Zero)
            throw new ArgumentException("La repetición indefinida requiere tiempo de ciclo positivo.");
        return options;
    }
}
