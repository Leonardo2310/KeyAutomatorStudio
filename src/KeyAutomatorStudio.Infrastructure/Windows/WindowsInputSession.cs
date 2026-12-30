using KeyAutomatorStudio.Core;

namespace KeyAutomatorStudio.Infrastructure.Windows;

public interface IWindowMessages
{
    nint Handle { get; }
    bool CheckAccess();
    event Action<int, nint, nint> Message;
}

// Owned by the window's message thread. RunAsync and CaptureNextAsync are explicit commands.
public sealed partial class WindowsInputSession : IAsyncDisposable
{
    // Raw Input has a single target per device class in the process.
    private static int _nativeOwner;
    private readonly IWindowMessages _window;
    private readonly IRawInput _raw;
    private readonly IWindowsInput _input;
    private readonly int _shellMessage;
    public event Action? WindowsChanged;
    public AutomationTarget[] AvailableWindows() => _input.AvailableWindows();
    public bool IsAvailable(AutomationTarget target) => _input.IsAvailable(target);
    private readonly WindowsHotkeyService _hotkey;
    private CancellationTokenSource? _stop;
    private Task<MacroExecutionResult>? _execution;
    private WindowsInputSimulator? _pendingRelease;
    private bool _closed;
    public WindowsKeyboardLayoutService Layout { get; }
    public WindowsDeviceService Devices { get; }
    public IMacroCompiler CreateCompiler() => new WindowsCompiler(new(_input), Layout.ActiveLayout);

    public WindowsInputSession(IWindowMessages window) : this(window, new User32(), new User32(), new User32()) { }

    internal WindowsInputSession(IWindowMessages window, IRawInput raw, IWindowsInput input, IHotkeys hotkeys)
    {
        if (window.Handle == 0) throw new ArgumentException("Se requiere una ventana activa.");
        _window = window;
        _input = input;
        _raw = raw;
        Layout = new(input);
        Devices = new(raw, Layout);
        _hotkey = new(hotkeys, window.Handle);
        if (raw is User32 && Interlocked.CompareExchange(ref _nativeOwner, 1, 0) != 0)
            throw new InvalidOperationException("Ya existe una sesión nativa.");
        try
        {
            window.Message += OnMessage;
            _raw.RegisterDevices(window.Handle, false);
            _shellMessage = _input.WatchWindows(window.Handle);
        }
        catch
        {
            window.Message -= OnMessage;
            if (raw is User32) Volatile.Write(ref _nativeOwner, 0);
            throw;
        }
    }

    private void OnMessage(int message, nint wParam, nint lParam)
    {
        // Shell notifications are hints, never proof of identity.
        if (_shellMessage != 0 && message == _shellMessage && wParam is 1 or 2)
            WindowsChanged?.Invoke();
        if (DesktopGuard.Interrupted(message, wParam)) Cancel();
        switch (message)
        {
            case 0x0312 when wParam == WindowsHotkeyService.Id: Cancel(); break;
            case 0x0051: Layout.Notify(lParam); break;
            case 0x00FE: Devices.Notify(lParam, wParam == 1); break;
            case 0x00FF when _recording != null: ReadRecording(lParam); break;
            case 0x00FF when _stop is null && wParam == 0: Devices.Receive(lParam); break;
        }
    }

    private void CheckIdle()
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        if (!_window.CheckAccess())
            throw new InvalidOperationException("Se requiere el hilo de la ventana con contexto de mensajes.");
        if (_stop != null || Devices.Capturing || _recording != null) throw new InvalidOperationException("Sesión ocupada.");
        if (_pendingRelease != null) throw new InvalidOperationException("Quedan entradas sin liberar. Cierre la sesión.");
    }

    public Task<CapturedInput> CaptureNextAsync(TimeSpan timeout, DeviceKind? kind = null,
        bool? pressed = true, CancellationToken cancellationToken = default, nint device = 0)
    {
        CheckIdle();
        return Devices.CaptureAsync(timeout, kind, pressed, cancellationToken, device);
    }

    public void Cancel() => _stop?.Cancel();

    public Task<MacroExecutionResult> RunAsync(MacroDefinition macro, MacroExecutionOptions? options = null,
        EmergencyHotkey? emergency = null, IProgress<MacroProgress>? progress = null,
        CancellationToken cancellationToken = default, Func<InputEvent, bool>? allow = null,
        AutomationTarget? destination = null)
    {
        CheckIdle();
        cancellationToken.ThrowIfCancellationRequested();
        options ??= new();
        if (!Enum.IsDefined(options.Destination) || !Enum.IsDefined(options.FocusLoss))
            throw new ArgumentException("Destino no válido.");
        if (options.Destination == DestinationMode.Global && (destination != null || allow != null))
            throw new ArgumentException("El modo global excluye los destinos restringidos.");
        if (_input is User32 && options.Destination != DestinationMode.Global && destination == null && allow == null)
            throw new InvalidOperationException("Selecciona una ventana de destino.");
        if (destination != null && !IsAvailable(destination))
            throw new InvalidOperationException("La ventana ya no está disponible. Selecciona otra.");
        _hotkey.Arm(emergency ?? EmergencyHotkey.Default);
        _stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        return _execution = ExecuteAsync(macro, options, progress, _stop, allow, destination);
    }

    private async Task<MacroExecutionResult> ExecuteAsync(MacroDefinition macro, MacroExecutionOptions options,
        IProgress<MacroProgress>? progress, CancellationTokenSource stop, Func<InputEvent, bool>? allow,
        AutomationTarget? destination)
    {
        try
        {
            var layout = Layout.ActiveLayout;
            var target = _window.Handle;
            ExecutionAccess CheckDestination(InputEvent? next)
            {
                if (!_input.IsDestination(destination!, false))
                {
                    if (_input is User32 && !destination!.StillExists()) return ExecutionAccess.Cancel;
                    return options.FocusLoss == FocusLossPolicy.Pause ? ExecutionAccess.Pause : ExecutionAccess.Cancel;
                }
                // A pointer outside the window never authorizes a click on another application.
                if (next is { Kind: not InputEventKind.Up } e &&
                    (e.Input?.Kind == InputKind.MouseButton || e.Kind == InputEventKind.Scroll) &&
                    !_input.IsDestination(destination!, true)) return ExecutionAccess.Cancel;
                return ExecutionAccess.Allow;
            }
            var simulator = new WindowsInputSimulator(_input, layout, e =>
            {
                bool cursor = e.Input?.Kind == InputKind.MouseButton || e.Kind == InputEventKind.Scroll;
                if ((_input is not User32 || DesktopGuard.IsCurrentThreadDesktop()) &&
                    (allow == null || (allow(e) && _input.IsTarget(target, cursor)))) return;
                stop.Cancel();
                stop.Token.ThrowIfCancellationRequested();
            });
            var engine = new MacroExecutionEngine(simulator, compiler: new WindowsCompiler(new(_input), layout),
                access: destination == null ? null : CheckDestination);
            var result = await Task.Run(() => engine.ExecuteAsync(macro, options, progress, stop.Token));
            try { simulator.RetryPending(); }
            catch (AggregateException error)
            {
                _pendingRelease = simulator;
                return result with
                {
                    State = MacroExecutionState.Failed,
                    Error = result.Error == null ? error : new AggregateException(result.Error, error)
                };
            }
            return result;
        }
        finally
        {
            _stop = null;
            stop.Dispose();
            _hotkey.Dispose();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_closed) return;
        _closed = true;
        _window.Message -= OnMessage;
        if (_shellMessage != 0) _input.UnwatchWindows(_window.Handle);
        EndRecording(discard: true);
        Devices.Cancel();
        Cancel();
        try
        {
            if (_execution is { IsCompleted: false }) await _execution;
        }
        finally
        {
            try
            {
                try { _pendingRelease?.RetryPending(); }
                finally { _hotkey.Dispose(); }
            }
            finally
            {
                try { _raw.RegisterDevices(_window.Handle, true); }
                finally { if (_raw is User32) Volatile.Write(ref _nativeOwner, 0); }
            }
        }
    }
}
