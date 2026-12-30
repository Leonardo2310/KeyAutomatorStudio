using System.ComponentModel;
using System.Runtime.InteropServices;

namespace KeyAutomatorStudio.Infrastructure.Windows;

[Flags]
public enum HotkeyModifiers : uint { Alt = 1, Control = 2, Shift = 4, Windows = 8 }
public readonly record struct EmergencyHotkey(HotkeyModifiers Modifiers, uint VirtualKey)
{
    public static EmergencyHotkey Default => new(HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x7A);
}

internal interface IHotkeys
{
    void Register(nint window, int id, EmergencyHotkey hotkey);
    void Unregister(nint window, int id);
}

internal sealed partial class User32 : IHotkeys
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(nint hwnd, int id);

    public void Register(nint window, int id, EmergencyHotkey hotkey)
    {
        if (!RegisterHotKey(window, id, (uint)hotkey.Modifiers | 0x4000, hotkey.VirtualKey))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
    }
    public void Unregister(nint window, int id)
    {
        if (!UnregisterHotKey(window, id)) throw new Win32Exception(Marshal.GetLastPInvokeError());
    }
}

internal sealed class WindowsHotkeyService(IHotkeys api, nint window) : IDisposable
{
    internal const int Id = 0x4B41;
    private bool _registered;

    public void Arm(EmergencyHotkey key)
    {
        if (_registered) throw new InvalidOperationException("Atajo ocupado.");
        if (key.VirtualKey is 0 or > 254 || ((uint)key.Modifiers & ~15u) != 0)
            throw new ArgumentOutOfRangeException(nameof(key));
        api.Register(window, Id, key);
        _registered = true;
    }

    public void Dispose()
    {
        if (!_registered) return;
        api.Unregister(window, Id);
        _registered = false;
    }
}

