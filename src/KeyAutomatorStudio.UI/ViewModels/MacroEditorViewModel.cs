using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.UI.Services;

namespace KeyAutomatorStudio.UI.ViewModels;

public sealed partial class ActionRow(int track, int index, string name, MacroAction action) : ObservableObject
{
    public int Track { get; } = track;
    public int Index { get; } = index;
    public string TrackName { get; } = name;
    public MacroAction Action { get; } = action;
    public TimeSpan End => Action.Start + Action.Duration;
    public string ActionTitle => EditorTime.ActionName(Action.Kind);
    public string Label => EditorTime.Label(Action);
    public string Start => EditorTime.Format(Action.Start,1) + " s";
    public string Duration => EditorTime.Format(Action.Duration,0) + " ms";
    public TimeSpan Gap { get; internal set; }
    public bool Overlap { get; internal set; }
    public string Wait => Overlap ? "Solapada" : EditorTime.Format(Gap,1) + " s";
    [ObservableProperty] private bool marked;
    [ObservableProperty] private bool current;
    [ObservableProperty] private bool playing;
}

public sealed partial class MacroEditorViewModel : ObservableObject
{
    private readonly Stack<MacroDefinition> _past = new(), _future = new();
    private ActionRow[] _clipboard = [];
    private readonly IMacroCompiler _compiler;
    public MacroDefinition Definition { get; private set; }
    public string Name
    {
        get => Definition.Name;
        set
        {
            if (value == Name || string.IsNullOrWhiteSpace(value)) return;
            Commit(Definition with { Name=value.Trim() }, Selected?.Action);
        }
    }

    [ObservableProperty] private ActionRow[] rows = [];
    [ObservableProperty] private ActionRow? selected;
    [ObservableProperty] private string[] tracks = [];
    [ObservableProperty] private int track;
    [ObservableProperty] private string trackName = "";
    [ObservableProperty] private bool timeline;
    [ObservableProperty] private double zoom = 90;
    [ObservableProperty] private bool snap = true;
    [ObservableProperty] private double position = -1;
    [ObservableProperty] private string validation = "";
    [ObservableProperty] private bool valid;
    [ObservableProperty] private string notice = "";
    public TimeSpan Length => Rows.Select(r=>r.End).DefaultIfEmpty().Max();
    public string Summary => $"{Rows.Length} {(Rows.Length == 1 ? "acción" : "acciones")}   ·   " +
        $"{Tracks.Length} {(Tracks.Length == 1 ? "pista" : "pistas")}   ·   {EditorTime.Format(Length,1)} s";
    public string Preview => string.Join("   →   ", Rows.Take(5).Select(x=>x.Label));
    public bool CanUndo => _past.Count > 0;
    public bool CanRedo => _future.Count > 0;
    private bool _dirty;

    public MacroEditorViewModel(MacroDefinition definition, IMacroCompiler? compiler = null)
    {
        Definition = definition;
        _compiler = compiler ?? new MacroCompiler();
        Reload(null);
        PropertyChanged += (_,e) =>
        {
            if (e.PropertyName is nameof(Kind) or nameof(Inputs) or nameof(StartText) or nameof(DurationText)
                or nameof(X) or nameof(Y) or nameof(Absolute) or nameof(Track))
            {
                _dirty = true;
                Valid = false;
                Validation = "Aplica los cambios de la acción antes de ejecutar.";
            }
        };
    }

    partial void OnTrackChanged(int value)
    {
        if (value >= 0 && value < Tracks.Length) TrackName = Tracks[value];
    }

    private void Reload(MacroAction? focus, int? preferredTrack = null)
    {
        var priorTrack = preferredTrack ?? Track;
        Tracks = Definition.Tracks.Select(t=>t.Name).ToArray();
        Rows = Definition.Tracks.SelectMany((t,i) => t.Actions.Select((a,j) => new ActionRow(i,j,t.Name,a)))
            .OrderBy(r=>r.Action.Start).ToArray();
        TimeSpan end = default;
        for (int i=0; i<Rows.Length; i++)
        {
            var row = Rows[i];
            row.Gap = row.Action.Start - (i==0 ? TimeSpan.Zero : Rows[i-1].End);
            row.Overlap = row.Action.Start < end || i>0 && row.Action.Start == Rows[i-1].Action.Start;
            if (row.End > end) end = row.End;
        }
        var chosen = Rows.FirstOrDefault(r=>ReferenceEquals(r.Action,focus)) ??
            Rows.FirstOrDefault(r=>r.Track == priorTrack);
        Selected = null;
        if (chosen != null) Select(chosen);
        else
        {
            Track = Math.Clamp(priorTrack,0,Tracks.Length-1);
            NewAction();
        }
        TrackName = Tracks[Track];
        foreach (var property in new[]{nameof(Name),nameof(Definition),nameof(Summary),nameof(Preview),
                     nameof(Length),nameof(CanUndo),nameof(CanRedo)}) OnPropertyChanged(property);
        Notice = "";
    }

    public void Validate()
    {
        if (_dirty) { Valid = false; Validation = "Aplica los cambios de la acción antes de ejecutar."; return; }
        try
        {
            var plan = _compiler.Compile(Definition);
            var options = Options();
            var wait = options.ResolveWait(plan.Duration);
            _ = plan.Duration + wait;
            Valid = true;
            Validation = Rows.Any(r=>r.Overlap) ? "Válida · Hay acciones simultáneas. Se conservan sus inicios." : "Macro válida";
            if (plan.Events.Count(e=>e.Kind==InputEventKind.Down) > plan.Events.Count(e=>e.Kind==InputEventKind.Up))
                Validation += " Se liberarán entradas pendientes al final de cada ciclo.";
        }
        catch (Exception e) when (e is ArgumentException or OverflowException)
        {
            Valid = false;
            Validation = e.Message;
        }
    }

    private void Commit(MacroDefinition next, MacroAction? focus = null, int? track = null)
    {
        if (Locked) return;
        _past.Push(Definition);
        _future.Clear();
        Definition = next;
        Reload(focus,track);
    }

    [RelayCommand] public void Undo() => Restore(_past,_future);
    [RelayCommand] public void Redo() => Restore(_future,_past);
    private void Restore(Stack<MacroDefinition> source, Stack<MacroDefinition> destination)
    {
        if (Locked || !source.TryPop(out var previous)) return;
        destination.Push(Definition);
        Definition = previous;
        Reload(null);
    }

    [RelayCommand]
    public void Select(ActionRow row)
    {
        if (Selected != null) Selected.Current = false;
        Selected = row;
        row.Current = true;
        Track = row.Track;
        LoadDraft(row.Action);
    }

    private void Update(IEnumerable<(int Track, MacroAction Action)> actions, MacroAction? focus = null)
    {
        var grouped = actions.ToLookup(a=>a.Track, a=>a.Action);
        var tracks = Definition.Tracks.Select((t,i)=>t with
            { Actions = grouped[i].OrderBy(a=>a.Start).ToArray() }).ToArray();
        foreach (var action in tracks.SelectMany(t=>t.Actions)) _ = action.Start + action.Duration;
        Commit(Definition with { Tracks=tracks },focus);
    }

    public void Replace(ActionRow row, MacroAction action, int track, bool ripple = false)
    {
        var shift = action.Start + action.Duration - row.End;
        var items = new List<(int,MacroAction)>();
        foreach (var other in Rows)
        {
            if (other == row) items.Add((track,action));
            else if (ripple && other.Action.Start >= row.End && other.Action.Start > row.Action.Start)
                items.Add((other.Track, other.Action with { Start=other.Action.Start + shift }));
            else items.Add((other.Track, other.Action));
        }
        Update(items,action);
    }

    [RelayCommand]
    public void TrackOperation(string operation)
    {
        if (Track < 0) return;
        var list = Definition.Tracks.ToList();
        int index = Track;
        var current = list[index];
        switch (operation)
        {
            case "add":
                index = list.Count;
                list.Add(new($"Pista {index+1}",[]));
                break;
            case "copy":
                index = list.Count;
                list.Add(new(current.Name+" · copia", current.Actions.Select(a=>a with { }).ToArray()));
                break;
            case "delete":
                if (list.Count == 1) { Notice = "Conserva al menos una pista."; return; }
                list.RemoveAt(index);
                index = Math.Min(index,list.Count-1);
                break;
            case "rename":
                if (string.IsNullOrWhiteSpace(TrackName)) { Notice="Escribe un nombre para la pista."; return; }
                list[index] = current with { Name=TrackName.Trim() };
                break;
            default: return;
        }
        Commit(Definition with { Tracks=list.ToArray() },null,index);
    }

    private ActionRow[] Selection() => Rows.Any(r=>r.Marked) ? Rows.Where(r=>r.Marked).ToArray() :
        Selected == null ? [] : [Selected];

    [RelayCommand] private void SelectAll()
    {
        bool select = !Rows.All(r=>r.Marked);
        foreach (var r in Rows) r.Marked = select;
        OnPropertyChanged(nameof(Selected));
    }
    [RelayCommand] public void Copy()
    {
        _clipboard = Selection();
        Notice = $"{_clipboard.Length} acciones copiadas";
    }
    [RelayCommand] public void Paste()
    {
        if (_clipboard.Length == 0) return;
        try
        {
            var offset = Length - _clipboard.Min(r=>r.Action.Start);
            var copies = _clipboard.Select(r=>(Track: Math.Min(r.Track,Tracks.Length-1),
                Action:r.Action with { Start=r.Action.Start+offset })).ToArray();
            foreach (var copy in copies) _ = copy.Action.Start + copy.Action.Duration;
            Update(Rows.Select(r=>(r.Track,r.Action)).Concat(copies), copies[0].Action);
        }
        catch (OverflowException) { Notice="El pegado excede el rango de tiempo."; }
    }
    [RelayCommand] public void Duplicate() { var old = _clipboard; Copy(); Paste(); _clipboard = old; }
    [RelayCommand] public void Delete()
    {
        var remove = Selection().ToHashSet();
        if (remove.Count != 0) Update(Rows.Where(r=>!remove.Contains(r)).Select(r=>(r.Track,r.Action)));
    }

    [RelayCommand] public void Move(string direction)
    {
        int i = Array.IndexOf(Rows, Selected);
        int j = i + (direction == "up" ? -1 : 1);
        if (i < 0 || j < 0 || j >= Rows.Length) return;
        var first = Rows[Math.Min(i,j)];
        var second = Rows[Math.Max(i,j)];
        if (first.End > second.Action.Start || first.Action.Start == second.Action.Start)
        {
            Notice = "Para separar acciones simultáneas, ajusta su inicio en la línea de tiempo.";
            return;
        }
        var a = first.Action with { Start = second.End - first.Action.Duration };
        var b = second.Action with { Start = first.Action.Start };
        Update(Rows.Select(r=>(r.Track,r == first ? a : r == second ? b : r.Action)), i<j ? a : b);
    }

    public void Seek(double seconds)
    {
        Position = seconds;
        foreach (var row in Rows)
            row.Playing = seconds >= row.Action.Start.TotalSeconds &&
                seconds < Math.Max(row.End.TotalSeconds,row.Action.Start.TotalSeconds+.12);
    }
}
