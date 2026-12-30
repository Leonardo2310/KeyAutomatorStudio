using System.ComponentModel;
using System.Runtime.InteropServices;

namespace KeyAutomatorStudio.Infrastructure.Windows;

public readonly record struct DesktopRect(int X, int Y, int Width, int Height)
{
    public (int X, int Y) Normalize(int x, int y)
    {
        static int Axis(int value, int origin, int size)
        {
            if (size <= 0) throw new InvalidOperationException("Escritorio inválido.");
            long pixel = (long)value - origin;
            if (pixel < 0 || pixel >= size) throw new ArgumentOutOfRangeException(nameof(value));
            return size == 1 ? 0 : (int)Math.Round(pixel * 65535d / (size - 1));
        }
        return (Axis(x, X, Width), Axis(y, Y, Height));
    }
}

public sealed record MonitorInfo(nint Handle, DesktopRect Bounds, uint? DpiX, uint? DpiY);

internal interface IDisplays
{
    DesktopRect Desktop { get; }
    IReadOnlyList<MonitorInfo> Monitors();
    (int X, int Y) Cursor();
}

public sealed class WindowsDisplayService
{
    private readonly IDisplays _api;
    public WindowsDisplayService() : this(new User32()) { }
    internal WindowsDisplayService(IDisplays api) => _api = api;
    public DesktopRect VirtualDesktop => _api.Desktop;
    public IReadOnlyList<MonitorInfo> Monitors => _api.Monitors();
    public (int X, int Y) Cursor => _api.Cursor();
    public (int X, int Y) RelativeTo(int originX, int originY)
    {
        var p = Cursor;
        return (p.X - originX, p.Y - originY);
    }
}

internal sealed partial class User32 : IDisplays
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }
    private delegate bool MonitorCallback(nint monitor, nint dc, ref Rect rect, nint data);
    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetThreadDpiAwarenessContext(nint context);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorCallback callback, nint data);
    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetPhysicalCursorPos(out System.Drawing.Point point);

    private static T Physical<T>(Func<T> read)
    {
        var previous = SetThreadDpiAwarenessContext(-4); // Per-monitor aware V2
        if (previous == 0) throw new Win32Exception(Marshal.GetLastPInvokeError());
        try { return read(); }
        finally { SetThreadDpiAwarenessContext(previous); }
    }

    public DesktopRect Desktop => Physical(() => new DesktopRect(GetSystemMetrics(76),
        GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79)));

    public IReadOnlyList<MonitorInfo> Monitors() => Physical(() =>
    {
        var items = new List<MonitorInfo>();
        bool Add(nint monitor, nint dc, ref Rect r, nint data)
        {
            bool ok = GetDpiForMonitor(monitor, 0, out var x, out var y) == 0;
            items.Add(new(monitor, new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top),
                ok ? x : null, ok ? y : null));
            return true;
        }
        if (!EnumDisplayMonitors(0, 0, Add, 0)) throw new Win32Exception(Marshal.GetLastPInvokeError());
        return items;
    });

    public (int X, int Y) Cursor() => GetPhysicalCursorPos(out var p)
        ? (p.X, p.Y) : throw new Win32Exception(Marshal.GetLastPInvokeError());
}
