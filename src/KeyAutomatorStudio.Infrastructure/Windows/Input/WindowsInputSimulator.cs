using KeyAutomatorStudio.Core;

namespace KeyAutomatorStudio.Infrastructure.Windows;

public sealed class InputDeliveryException(int requested, uint sent, int error)
    : IOException($"SendInput insertó {sent} de {requested} eventos. Código Win32: {error}.")
{
    public int Requested { get; } = requested;
    public uint Sent { get; } = sent;
    public int NativeError { get; } = error;
}

public sealed class WindowsInputSimulator : IInputSimulator
{
    private readonly IWindowsInput _api;
    private readonly WindowsInputMapper _mapper;
    private readonly nint _layout;
    private readonly Dictionary<(InputKind, int, bool), INPUT> _releases = new();

    // Only the armed Windows session constructs the real adapter.
    private readonly Action<InputEvent>? _check;

    internal WindowsInputSimulator(IWindowsInput api, nint layout, Action<InputEvent>? check = null)
    {
        _check = check;
        _api = api;
        _mapper = new(api);
        _layout = layout;
    }

    public ValueTask SendAsync(InputEvent input, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (input.Kind != InputEventKind.Up) _check?.Invoke(input);
        cancellationToken.ThrowIfCancellationRequested();
        if (input.Kind == InputEventKind.Down)
        {
            var key = Identity(input);
            if (_releases.ContainsKey(key)) throw new InvalidOperationException("Entrada ya presionada.");
            var up = _mapper.Map(input with { Kind = InputEventKind.Up }, _layout)[0];
            Send(_mapper.Map(input, _layout));
            _releases.Add(key, up);
        }
        else if (input.Kind == InputEventKind.Up)
        {
            var key = Identity(input);
            if (_releases.TryGetValue(key, out var release))
            {
                Send([release]);
                _releases.Remove(key);
            }
        }
        else Send(_mapper.Map(input, _layout));
        return ValueTask.CompletedTask;
    }

    private static (InputKind, int, bool) Identity(InputEvent e) =>
        (e.Input!.Kind, e.Input.Code, e.Input.Extended);

    private void Send(INPUT[] events)
    {
        var (sent, error) = _api.Send(events);
        if (sent != events.Length) throw new InputDeliveryException(events.Length, sent, error);
    }

    internal void RetryPending()
    {
        var errors = new List<Exception>();
        foreach (var key in _releases.Keys.Reverse().ToArray())
        {
            try
            {
                Send([_releases[key]]);
                _releases.Remove(key);
            }
            catch (Exception ex) { errors.Add(ex); }
        }
        if (errors.Count > 0) throw new AggregateException(errors);
    }
}
