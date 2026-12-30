using KeyAutomatorStudio.Core;

namespace KeyAutomatorStudio.Infrastructure.Windows;

public sealed record CapturedInput(InputDescriptor Input, int? VirtualKey, int? ScanCode,
    string Name, DeviceKind DeviceKind, nint Device, bool Pressed);

public sealed class WindowsDeviceService
{
    private readonly IRawInput _api;
    private readonly WindowsKeyboardLayoutService _layout;
    private TaskCompletionSource<CapturedInput>? _pending;
    private DeviceKind? _filter;
    private bool? _pressed;
    private nint _device;

    internal WindowsDeviceService(IRawInput api, WindowsKeyboardLayoutService layout)
    {
        _api = api;
        _layout = layout;
    }

    public IReadOnlyList<InputDevice> Enumerate() => _api.Devices();
    public event Action<nint, bool>? DeviceChanged;
    internal void Notify(nint handle, bool connected) => DeviceChanged?.Invoke(handle, connected);
    public bool Capturing => _pending is not null;
    public bool CapturingMouse => Capturing && _filter == DeviceKind.Mouse;
    internal void Cancel() => _pending?.TrySetCanceled();

    internal async Task<CapturedInput> CaptureAsync(TimeSpan timeout, DeviceKind? kind, bool? pressed,
        CancellationToken cancellationToken, nint device)
    {
        if (timeout <= TimeSpan.Zero || kind == DeviceKind.Hid) throw new ArgumentOutOfRangeException();
        cancellationToken.ThrowIfCancellationRequested();
        if (Capturing) throw new InvalidOperationException("Ya hay una captura activa.");
        _filter = kind;
        _device = device;
        _pressed = pressed;
        var source = new TaskCompletionSource<CapturedInput>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending = source;
        try { return await source.Task.WaitAsync(timeout, cancellationToken); }
        finally { _pending = null; }
    }

    internal void Receive(nint handle)
    {
        if (_pending is not { Task.IsCompleted: false } source) return;
        if (_api.Read(handle) is not { } packet || (_filter.HasValue && packet.Kind != _filter)) return;
        if (_device != 0 && packet.Device != _device) return;
        var result = _layout.Describe(packet);
        if (result != null && (_pressed == null || result.Pressed == _pressed)) source.TrySetResult(result);
    }
}
