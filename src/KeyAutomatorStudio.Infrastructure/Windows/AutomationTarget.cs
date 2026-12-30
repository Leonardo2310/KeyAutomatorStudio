using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace KeyAutomatorStudio.Infrastructure.Windows;

public sealed record AutomationTarget(nint Handle, uint ProcessId, string Title)
{
    public uint ThreadId { get; init; }
    public long ProcessStart { get; init; }
    internal string? Executable { get; init; }
    public string ApplicationName { get; init; } = "Aplicación de Windows";
    public string Label => $"{Title} · {ApplicationName}";

    public bool SameIdentity(AutomationTarget other) =>
        Handle == other.Handle && ProcessId == other.ProcessId &&
        ThreadId == other.ThreadId && ProcessStart == other.ProcessStart;

    // Keep the packet path free of process opens and icon lookup.
    internal bool StillExists() => GetWindowThreadProcessId(Handle, out var owner) == ThreadId &&
        ThreadId != 0 && owner == ProcessId;
    internal bool Matches() => IsWindowVisible(Handle) && StillExists();
    internal bool IsAvailable() => Inspect(Handle) is { } current && SameIdentity(current);

    public static AutomationTarget[] Available()
    {
        var windows = new List<AutomationTarget>();
        if (!EnumWindows((handle, _) =>
        {
            if (Inspect(handle) is { } target) windows.Add(target);
            return true;
        }, 0)) throw new Win32Exception();
        return windows.ToArray();
    }

    private static AutomationTarget? Inspect(nint handle)
    {
        uint thread = GetWindowThreadProcessId(handle, out var pid);
        if (thread == 0 || pid == Environment.ProcessId || handle == GetShellWindow() ||
            !IsWindowVisible(handle) || !IsWindowEnabled(handle)) return null;

        const int toolWindow = 0x80, noActivate = 0x08000000, appWindow = 0x40000;
        int style = GetWindowLongW(handle, -20);
        nint owner = GetWindow(handle, 4); // GW_OWNER
        if ((style & (toolWindow | noActivate)) != 0 ||
            (owner != 0 && (style & appWindow) == 0 && IsWindowEnabled(owner)) ||
            DwmGetWindowAttribute(handle, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            return null;

        var buffer = new char[1024];
        int length = GetWindowTextW(handle, buffer, buffer.Length);
        if (length <= 0) return null;
        string title = new string(buffer, 0, length).Trim();
        if (title.Length == 0) return null;

        using var process = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if (process.IsInvalid || !GetProcessTimes(process, out long start, out _, out _, out _)) return null;
        int size = buffer.Length;
        string? path = QueryFullProcessImageNameW(process, 0, buffer, ref size) ? new(buffer, 0, size) : null;
        var target = new AutomationTarget(handle, pid, title)
        {
            ThreadId = thread, ProcessStart = start, Executable = path,
            ApplicationName = Path.GetFileNameWithoutExtension(path) ?? "Aplicación de Windows"
        };
        return target.Matches() ? target : null;
    }

    // Window and class icons are borrowed. Never wait indefinitely for another UI thread.
    public T? ReadIcon<T>(Func<nint, T> copy) where T : class
    {
        if (ThreadId == 0 || !StillExists()) return null;
        const uint getIcon = 0x007F, abortIfHung = 2;
        if (SendMessageTimeoutW(Handle, getIcon, 2, 0, abortIfHung, 40, out var windowIcon) != 0 && windowIcon != 0)
            return copy(windowIcon);
        foreach (int index in new[] { -34, -14 }) // GCLP_HICONSM, GCLP_HICON
        {
            nint icon = Environment.Is64BitProcess ? GetClassLongPtrW(Handle, index) : GetClassLongW(Handle, index);
            if (icon != 0) return copy(icon);
        }
        if (Executable == null || Executable.StartsWith(@"\\", StringComparison.Ordinal)) return null;
        ExtractIconExW(Executable, 0, 0, out var small, 1);
        if (small == 0) return null;
        try { return copy(small); }
        finally { DestroyIcon(small); }
    }

    private delegate bool Visit(nint window, nint parameter);
    [DllImport("user32.dll", SetLastError=true)] private static extern bool EnumWindows(Visit callback, nint parameter);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(nint window);
    [DllImport("user32.dll")] private static extern nint SendMessageTimeoutW(nint window, uint message,
        nint wParam, nint lParam, uint flags, uint timeoutMs, out nint result);
    [DllImport("user32.dll")] private static extern nint GetShellWindow();
    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, int command);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint window, int index);
    [DllImport("user32.dll")] private static extern nint GetClassLongPtrW(nint window, int index);
    [DllImport("user32.dll")] private static extern nint GetClassLongW(nint window, int index);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    private static extern int GetWindowTextW(nint window, [Out] char[] text, int length);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
    [DllImport("kernel32.dll")] private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(SafeProcessHandle process, out long start, out long end, out long kernel, out long user);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    private static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, int flags, [Out] char[] path, ref int length);
    [DllImport("shell32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    private static extern uint ExtractIconExW(string path, int index, nint large, out nint small, int count);
}
