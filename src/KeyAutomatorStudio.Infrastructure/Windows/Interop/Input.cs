using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

[assembly: InternalsVisibleTo("KeyAutomatorStudio.Tests")]

namespace KeyAutomatorStudio.Infrastructure.Windows;

[Flags]
internal enum KeyFlags : uint { Extended = 1, Up = 2, Scan = 8 }

[Flags]
internal enum MouseFlags : uint
{
    Move = 1, LeftDown = 2, LeftUp = 4, RightDown = 8, RightUp = 16,
    MiddleDown = 32, MiddleUp = 64, XDown = 128, XUp = 256,
    Wheel = 0x800, HorizontalWheel = 0x1000, VirtualDesktop = 0x4000, Absolute = 0x8000
}

[StructLayout(LayoutKind.Sequential)]
internal struct KEYBDINPUT
{
    public ushort Vk, Scan;
    public KeyFlags Flags;
    public uint Time;
    public nuint ExtraInfo;
}

[StructLayout(LayoutKind.Sequential)]
internal struct MOUSEINPUT
{
    public int X, Y;
    public uint Data;
    public MouseFlags Flags;
    public uint Time;
    public nuint ExtraInfo;
}

[StructLayout(LayoutKind.Explicit)]
internal struct InputUnion
{
    [FieldOffset(0)] public KEYBDINPUT Keyboard;
    [FieldOffset(0)] public MOUSEINPUT Mouse;
}

[StructLayout(LayoutKind.Sequential)]
internal struct INPUT
{
    public uint Type;
    public InputUnion Data;
    internal const uint Marker = 0x4B415331;

    public static INPUT Key(ushort vk, ushort scan, KeyFlags flags) => new()
    {
        Type = 1,
        Data = new() { Keyboard = new() { Vk = vk, Scan = scan, Flags = flags, ExtraInfo = Marker } }
    };

    public static INPUT Mouse(MouseFlags flags, int data = 0, int x = 0, int y = 0) => new()
    {
        Data = new() { Mouse = new() { Flags = flags, Data = unchecked((uint)data), X = x, Y = y, ExtraInfo = Marker } }
    };
}

internal interface IWindowsInput
{
    (uint Sent, int Error) Send(INPUT[] events);
    nint Layout { get; }
    uint Map(uint code, uint mode, nint layout);
    string KeyName(int parameter);
    DesktopRect Desktop { get; }
    bool IsTarget(nint handle, bool checkCursor);
    bool IsDestination(AutomationTarget target, bool checkCursor);
    AutomationTarget[] AvailableWindows();
    bool IsAvailable(AutomationTarget target);
    int WatchWindows(nint window);
    void UnwatchWindows(nint window);
}

internal sealed partial class User32 : IWindowsInput
{
    public AutomationTarget[] AvailableWindows() => AutomationTarget.Available();
    public bool IsAvailable(AutomationTarget target) => target.IsAvailable();
    public int WatchWindows(nint window)
    {
        int message = RegisterWindowMessageW("SHELLHOOK");
        return message != 0 && RegisterShellHookWindow(window) ? message : 0;
    }
    public void UnwatchWindows(nint window) => DeregisterShellHookWindow(window);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    private static extern int RegisterWindowMessageW(string message);
    [DllImport("user32.dll")] private static extern bool RegisterShellHookWindow(nint window);
    [DllImport("user32.dll")] private static extern bool DeregisterShellHookWindow(nint window);

    public bool IsDestination(AutomationTarget target, bool checkCursor) =>
        target.Matches() && IsTarget(target.Handle, checkCursor);
    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern nint WindowFromPhysicalPoint(System.Drawing.Point point);
    [DllImport("user32.dll")]
    private static extern nint GetAncestor(nint window, uint flags);

    public bool IsTarget(nint handle, bool checkCursor) =>
        GetForegroundWindow() == handle && (!checkCursor ||
            (GetPhysicalCursorPos(out var point) && GetAncestor(WindowFromPhysicalPoint(point), 2) == handle));

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, [In] INPUT[] events, int size);
    [DllImport("user32.dll")]
    private static extern nint GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")]
    private static extern uint MapVirtualKeyExW(uint code, uint type, nint layout);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetKeyNameTextW(int parameter, [Out] char[] name, int length);

    public nint Layout => GetKeyboardLayout(0);
    public uint Map(uint code, uint mode, nint layout) => MapVirtualKeyExW(code, mode, layout);
    public string KeyName(int parameter)
    {
        var buffer = new char[128];
        return new(buffer, 0, GetKeyNameTextW(parameter, buffer, buffer.Length));
    }

    public (uint Sent, int Error) Send(INPUT[] events)
    {
        uint count = SendInput((uint)events.Length, events, Marshal.SizeOf<INPUT>());
        return (count, Marshal.GetLastPInvokeError());
    }
}
