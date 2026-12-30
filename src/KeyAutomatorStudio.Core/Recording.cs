namespace KeyAutomatorStudio.Core;

public sealed record RecordingOptions(bool Keyboard = true, bool Buttons = true, bool Movement = false,
    bool Wheel = true, bool Absolute = true, int Precision = 1, int Countdown = 5, bool Logical = false)
{
    public void Validate(bool requireInput = true)
    {
        if (requireInput && !(Keyboard || Buttons || Movement || Wheel) || Precision is < 0 or > 2 || Countdown is < 0 or > 60)
            throw new ArgumentException("Elige al menos una entrada, precisión válida y cuenta de 0 a 60 s.");
    }
}

public enum RecorderState { Ready, Recording, Paused, Stopped, Cancelled }
public sealed record RecordingResult(MacroDefinition Definition, int Incomplete, int Ignored);
public interface IRecordingSession<in TTarget>
{
    bool RecordingTargetActive { get; }
    string RecordingWarning { get; }
    IInputRecorder PrepareRecording(TTarget source, RecordingOptions options);
    void StartSegment();
    bool CheckRecording();
    void PauseRecording(string reason = "");
    void EndRecording(bool discard);
}

public interface IInputRecorder
{
    RecorderState State { get; }
    TimeSpan Elapsed { get; }
    IReadOnlyList<InputEvent> Events { get; }
}

public sealed class RecordingBuffer(TimeProvider time) : IInputRecorder
{
    public const int Limit = 50000;
    private readonly List<InputEvent> _events = [];
    private long _origin;
    private TimeSpan _previous;
    public IReadOnlyList<InputEvent> Events => _events;
    public RecorderState State { get; private set; }
    public TimeSpan Elapsed => State == RecorderState.Recording ?
        _previous + time.GetElapsedTime(_origin) : _previous;

    public void Start()
    {
        if (State is not (RecorderState.Ready or RecorderState.Paused)) throw new InvalidOperationException();
        _origin = time.GetTimestamp();
        State = RecorderState.Recording;
    }

    public void Append(InputEvent input)
    {
        if (State != RecorderState.Recording || _events.Count >= Limit) return;
        var at = Elapsed;
        // Preserve packet order across tracks even on equal clock readings.
        if (_events.Count > 0 && at <= _events[^1].Offset) at = _events[^1].Offset + TimeSpan.FromTicks(1);
        _events.Add(input with { Offset = at });
    }

    public void Pause()
    {
        if (State != RecorderState.Recording) return;
        _previous = Elapsed;
        State = RecorderState.Paused;
    }

    public void Stop()
    {
        Pause();
        if (State == RecorderState.Paused) State = RecorderState.Stopped;
    }

    public void Cancel()
    {
        State = RecorderState.Cancelled;
        _previous = default;
        _events.Clear();
    }
}

public static class RecordingConverter
{
    public static RecordingResult Convert(IReadOnlyList<InputEvent> events, TimeSpan end, int precision)
    {
        var keyboard = new List<MacroAction>();
        var buttons = new List<MacroAction>();
        var movement = new List<MacroAction>();
        var pressed = new Dictionary<(InputKind, int, bool), InputEvent>();
        int incomplete = 0, ignored = 0;
        TimeSpan window = TimeSpan.FromMilliseconds(precision switch { 0 => 0, 1 => 12, 2 => 32, _ => throw new ArgumentException() });
        var last = TimeSpan.Zero;
        int moves = 0;

        void Release(InputEvent down, TimeSpan at)
        {
            var duration = at - down.Offset;
            var id = down.Input!;
            bool mouse = id.Kind == InputKind.MouseButton;
            bool hold = duration >= TimeSpan.FromMilliseconds(350);
            var kind = mouse ? (hold ? MacroActionKind.MouseHold : MacroActionKind.MouseClick)
                : (hold ? MacroActionKind.KeyHold : MacroActionKind.KeyPress);
            (mouse ? buttons : keyboard).Add(new(kind, down.Offset, duration, [id]));
        }

        for (int i = 0; i < events.Count; i++)
        {
            var e = events[i];
            if (e.Offset < last) throw new ArgumentException("Eventos fuera de orden.");
            last = e.Offset;
            if (e.Kind == InputEventKind.Move)
            {
                var x = e.DeltaX;
                var y = e.DeltaY;
                var at = e.Offset;
                // Never compress the first sample, a drag or a change of direction.
                if (moves++ > 0 && !pressed.Values.Any(p => p.Input?.Kind == InputKind.MouseButton))
                {
                    while (i + 1 < events.Count && events[i + 1] is { Kind: InputEventKind.Move } next &&
                           next.Absolute == e.Absolute && next.Offset - e.Offset < window)
                    {
                        var previous = events[i - 1];
                        if (e.Absolute)
                        {
                            if (Math.Sign((long)x - previous.DeltaX) != Math.Sign((long)next.DeltaX - x) ||
                                Math.Sign((long)y - previous.DeltaY) != Math.Sign((long)next.DeltaY - y)) break;
                        }
                        else if (Math.Sign(x) != Math.Sign(next.DeltaX) || Math.Sign(y) != Math.Sign(next.DeltaY)) break;
                        x = e.Absolute ? next.DeltaX : checked(x + next.DeltaX);
                        y = e.Absolute ? next.DeltaY : checked(y + next.DeltaY);
                        at = next.Offset;
                        i++;
                    }
                }
                movement.Add(new(MacroActionKind.MouseMove, at, default, null, x, y) { Absolute = e.Absolute });
                continue;
            }
            moves = 0;
            if (e.Kind == InputEventKind.Scroll)
            {
                buttons.Add(new(MacroActionKind.MouseScroll, e.Offset, default, null, e.DeltaX, e.DeltaY));
                continue;
            }
            if (e.Input is not { } input) { ignored++; continue; }
            // A layout change can alter the logical key while the physical key is still down.
            var identity = input.RecordedScanCode is int scan && input.Kind != InputKind.MouseButton
                ? (InputKind.ScanCode, scan, input.Extended) : input.Identity;
            if (e.Kind == InputEventKind.Down)
            {
                if (!pressed.TryAdd(identity, e))
                {
                    if (input.Kind == InputKind.MouseButton) ignored++;
                    else keyboard.Add(new(MacroActionKind.KeyRepeat, e.Offset, default, [pressed[identity].Input!]));
                }
            }
            else if (pressed.Remove(identity, out var down)) Release(down, e.Offset);
            else ignored++;
        }
        foreach (var down in pressed.Values)
        {
            Release(down, end > last ? end : last + TimeSpan.FromTicks(1));
            incomplete++;
        }
        var tracks = new List<MacroTrack>();
        void Add(string name, List<MacroAction> actions)
        {
            if (actions.Count > 0) tracks.Add(new(name, actions.OrderBy(a => a.Start).ToArray()));
        }
        Add("Teclado", keyboard);
        Add("Mouse", buttons);
        Add("Movimiento", movement);
        var definition = new MacroDefinition("Grabación", tracks.ToArray());
        new MacroCompiler().Validate(definition);
        return new(definition, incomplete, ignored);
    }
}
