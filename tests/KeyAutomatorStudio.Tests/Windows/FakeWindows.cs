using System.ComponentModel;
using KeyAutomatorStudio.Infrastructure.Windows;

namespace KeyAutomatorStudio.Tests.Windows;

internal sealed class FakeWindows : IWindowsInput, IHotkeys, IWindowMessages, IRawInput, IDisplays
{
    public nint Handle => 100;
    public bool CheckAccess() => true;
    public nint Layout { get; set; } = 0x080A;
    public bool Foreground { get; set; } = true;
    public AutomationTarget[] Windows { get; set; } = [new(200, 1, "Test")];
    public int Enumerations;
    public AutomationTarget[] AvailableWindows()
    {
        Interlocked.Increment(ref Enumerations);
        return Windows;
    }
    public bool IsAvailable(AutomationTarget target) => Windows.Any(target.SameIdentity);
    public const int ShellMessage = 0xC012;
    public int WatchWindows(nint window) => ShellMessage;
    public void UnwatchWindows(nint window) { }
    public bool IsTarget(nint handle, bool checkCursor) => Foreground && handle == Handle;
    public bool IsDestination(AutomationTarget target, bool checkCursor) => Foreground && target.Handle == 200;
    public DesktopRect Desktop => new(-1920, -120, 3840, 1200);
    public IReadOnlyList<MonitorInfo> Monitors() =>
        [new(1, new(-1920, -120, 1920, 1080), 144, 144), new(2, new(0, 0, 1920, 1080), 96, 96)];
    public (int X, int Y) Cursor() => (-100, 200);
    public uint Map(uint code, uint mode, nint layout) => (mode, code) switch
    {
        (4, 0x48) => 0x23, (4, 0xA2) => 0x1D, (4, 0xA3) => 0xE01D,
        (4, 0xA0) => 0x2A, (4, 0xA1) => 0x36, (4, 0xA4) => 0x38, (4, 0xA5) => 0xE038,
        (4, 0x2C) => 0xE037, (4, 0x60) => 0x52, (4, 0x2D) => 0xE052,
        (3, 0xE01D) => 0xA3, _ => 0
    };
    public string KeyName(int parameter) => $"key:{parameter:X}";
    public List<INPUT[]> Calls { get; } = [];
    public Func<int, (uint Sent, int Error)>? Result { get; set; }
    public (uint Sent, int Error) Send(INPUT[] events)
    {
        Calls.Add(events);
        return Result?.Invoke(Calls.Count) ?? ((uint)events.Length, 0);
    }
    public EmergencyHotkey? Registered { get; private set; }
    public bool Conflict { get; set; }
    public void Register(nint window, int id, EmergencyHotkey hotkey)
    {
        if (Conflict) throw new Win32Exception(1409);
        Registered = hotkey;
    }
    public void Unregister(nint window, int id) => Registered = null;
    public event Action<int, nint, nint>? Message;
    public void Raise(int message, nint w = 0, nint l = 0) => Message?.Invoke(message, w, l);
    public bool Listening { get; private set; }
    public int Reads { get; private set; }
    public RawPacket? Packet { get; set; }
    public IReadOnlyList<InputDevice> Devices() => [new(7, DeviceKind.Hid, null)];
    public bool Sink { get; private set; }
    public bool Password { get; set; }
    public bool Sensitive(bool checkTitle = false) => Password;
    public void RegisterDevices(nint window, bool remove, bool recording = false)
    {
        Listening = !remove;
        Sink = recording;
    }
    public RawPacket? Read(nint handle)
    {
        Reads++;
        return Packet;
    }
}
