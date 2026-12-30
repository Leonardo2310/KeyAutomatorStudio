using System.ComponentModel;
using System.Runtime.InteropServices;
using KeyAutomatorStudio.Core;

namespace KeyAutomatorStudio.Infrastructure.Windows;

internal sealed partial class User32
{
    [StructLayout(LayoutKind.Sequential)]
    private struct GuiInfo
    {
        public int Size, Flags;
        public nint Active, Focus, Capture, Menu, Move, Caret;
        public int Left, Top, Right, Bottom;
    }
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint hwnd, [Out] char[] name, int length);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(nint hwnd, [Out] char[] text, int length);

    public bool Sensitive(bool checkTitle = false)
    {
        var info = new GuiInfo { Size = Marshal.SizeOf<GuiInfo>() };
        if (!GetGUIThreadInfo(0, ref info) || info.Focus == 0) return true;
        if (checkTitle)
        {
            var title = new char[512];
            int length = GetWindowText(info.Active, title, title.Length);
            if (WindowsInputSession.SensitiveTitle(new string(title, 0, length))) return true;
        }
        var buffer = new char[128];
        int count = GetClassName(info.Focus, buffer, buffer.Length);
        var name = new string(buffer, 0, count);
        return count == 0 || name.Contains("Password", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Edit", StringComparison.OrdinalIgnoreCase) && (GetWindowLongW(info.Focus, -16) & 32) != 0;
    }
}

public sealed partial class WindowsInputSession : IRecordingSession<AutomationTarget>
{
    private RecordingBuffer? _recording;
    private AutomationTarget? _source;
    private RecordingOptions _options = new();
    private (int X, int Y) _cursor;
    public string RecordingWarning { get; private set; } = "";
    public bool RecordingTargetActive => _source != null && _input.IsDestination(_source, false);
    private static readonly string[] SensitiveTerms =
        ["password", "contraseña", "sign in", "iniciar sesión", "login", "authentication", "autenticación"];
    internal static bool SensitiveTitle(string title) =>
        SensitiveTerms.Any(s => title.Contains(s, StringComparison.OrdinalIgnoreCase));

    public IInputRecorder PrepareRecording(AutomationTarget source, RecordingOptions options)
    {
        CheckIdle();
        options.Validate();
        if (source.Handle == 0 || source.Handle == _window.Handle || SensitiveTitle(source.Title))
            throw new ArgumentException("Destino vacío o posiblemente sensible. Selecciona otra ventana.");
        if (!IsAvailable(source))
            throw new InvalidOperationException("La ventana ya no está disponible. Selecciona otra.");
        _options = options;
        _source = source;
        RecordingWarning = "";
        return _recording = new RecordingBuffer(TimeProvider.System);
    }

    public void StartSegment()
    {
        if (_recording is not { State: RecorderState.Ready or RecorderState.Paused } || _source == null)
            throw new InvalidOperationException("Prepara la grabación primero.");
        if (!IsAvailable(_source) || !_input.IsDestination(_source, false) || _raw.Sensitive(checkTitle: true))
            throw new InvalidOperationException("Activa la ventana elegida y evita los campos sensibles.");
        RecordingWarning = "";
        if (_options.Movement) _cursor = _raw.Cursor();
        _raw.RegisterDevices(_window.Handle, false, true);
        _recording.Start();
        if (_options.Movement && _options.Absolute && _input.IsDestination(_source, true))
            _recording.Append(new(default, InputEventKind.Move, null, _cursor.X, _cursor.Y) { Absolute = true });
    }

    public void PauseRecording(string reason = "")
    {
        if (_recording?.State != RecorderState.Recording) return;
        _recording.Pause();
        RecordingWarning = reason;
        try { _raw.RegisterDevices(_window.Handle, false); }
        catch (Win32Exception e) { RecordingWarning = e.Message; }
    }

    public void EndRecording(bool discard)
    {
        PauseRecording();
        if (discard) _recording?.Cancel();
        else _recording?.Stop();
        _recording = null;
        _source = null;
    }

    public bool CheckRecording() => CheckRecording(checkTitle: true);

    private bool CheckRecording(bool checkTitle)
    {
        if (_recording?.State != RecorderState.Recording || _source == null) return false;
        if (_recording.Events.Count >= RecordingBuffer.Limit)
            PauseRecording("Límite de eventos alcanzado. Detén la grabación.");
        else if (!_input.IsDestination(_source, false) || _raw.Sensitive(checkTitle))
            PauseRecording("Pausa de privacidad · cambió el foco o se detectó un campo sensible.");
        return _recording.State == RecorderState.Recording;
    }

    private void ReadRecording(nint handle)
    {
        if (!CheckRecording(checkTitle: false) || _raw.Read(handle) is not { } p || p.Device == 0 || p.Extra == INPUT.Marker) return;
        var buffer = _recording!;
        if (p.Kind == DeviceKind.Keyboard && _options.Keyboard && Layout.Describe(p, includeName: false) is { } key)
        {
            var id = key.Input;
            if (_options.Logical && key.VirtualKey is > 0 and <= 254)
                id = id with { Kind = InputKind.VirtualKey, Code = key.VirtualKey.Value };
            buffer.Append(new(default, key.Pressed ? InputEventKind.Down : InputEventKind.Up,
                id with { RecordedVirtualKey = key.VirtualKey, RecordedScanCode = key.ScanCode }));
        }
        if (p.Kind != DeviceKind.Mouse || !_input.IsDestination(_source!, true)) return;
        if (_options.Movement && (p.Absolute || p.X != 0 || p.Y != 0))
        {
            try
            {
                var position = _raw.Cursor();
                int x = _options.Absolute ? position.X : p.Absolute ? position.X - _cursor.X : p.X;
                int y = _options.Absolute ? position.Y : p.Absolute ? position.Y - _cursor.Y : p.Y;
                if (_options.Absolute ? position != _cursor : x != 0 || y != 0)
                    buffer.Append(new(default, InputEventKind.Move, null, x, y) { Absolute = _options.Absolute });
                _cursor = position;
            }
            catch (Win32Exception e) { PauseRecording(e.Message); return; }
        }
        if (_options.Buttons)
            for (int bit = 0; bit < 10; bit++)
                if ((p.Flags & (1 << bit)) != 0)
                    buffer.Append(new(default, bit % 2 == 0 ? InputEventKind.Down : InputEventKind.Up,
                        new(InputKind.MouseButton, bit / 2 + 1)));
        if (_options.Wheel && (p.Flags & 0xC00) != 0 && p.Wheel != 0)
            buffer.Append(new(default, InputEventKind.Scroll, null,
                (p.Flags & 0x800) != 0 ? p.Wheel : 0, (p.Flags & 0x400) != 0 ? p.Wheel : 0));
    }
}
