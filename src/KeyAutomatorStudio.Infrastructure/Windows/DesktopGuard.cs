using System.Runtime.InteropServices;

namespace KeyAutomatorStudio.Infrastructure.Windows;

public sealed class DesktopGuard(nint window) : IDisposable
{
    [DllImport("wtsapi32")] private static extern bool WTSRegisterSessionNotification(nint window, uint flags);
    [DllImport("wtsapi32")] private static extern bool WTSUnRegisterSessionNotification(nint window);
    [DllImport("user32")] private static extern nint OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32")] private static extern bool CloseDesktop(nint desktop);
    [DllImport("user32")] private static extern nint GetThreadDesktop(uint thread);
    [DllImport("kernel32")] private static extern uint GetCurrentThreadId();
    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern bool GetUserObjectInformation(nint handle, int index, [Out] char[] text, int size, out int required);

    private readonly bool _registered = WTSRegisterSessionNotification(window, 0);
    private readonly string? _desktop = Name(GetThreadDesktop(GetCurrentThreadId()));

    private static string? Name(nint handle)
    {
        var name = new char[256];
        return handle != 0 && GetUserObjectInformation(handle, 2, name, name.Length * 2, out int bytes) && bytes >= 4
            ? new string(name, 0, bytes / 2 - 1) : null;
    }

    public bool IsCurrent() => IsCurrent(_desktop);

    internal static bool IsCurrentThreadDesktop() => IsCurrent(Name(GetThreadDesktop(GetCurrentThreadId())));

    private static bool IsCurrent(string? desktop)
    {
        nint active = OpenInputDesktop(0, false, 1);
        if (active == 0) return false;
        try { return desktop != null && Name(active) == desktop; }
        finally { CloseDesktop(active); }
    }

    public static bool Interrupted(int message, nint reason) => message switch
    {
        0x02B1 => reason is 2 or 4 or 6 or 7, // console or remote disconnect, logoff, lock
        0x0218 => reason is 0 or 4 or 7 or 18, // suspend and resume
        0x0011 or 0x0016 => true, // end session
        _ => false
    };

    public void Dispose()
    {
        if (_registered) WTSUnRegisterSessionNotification(window);
    }
}
