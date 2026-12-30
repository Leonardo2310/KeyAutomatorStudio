using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using KeyAutomatorStudio.Core;

namespace KeyAutomatorStudio.Infrastructure.Windows;

public sealed record KeyboardLayout(nint Handle, string Name);
public sealed record KeyLegend(int? Vk, string Normal, string Shift, string AltGr, bool Dead = false,
    int? Scan = null, bool Extended = false);

public interface IKeyboardLayouts
{
    nint ActiveLayout { get; }
    event Action<nint>? Changed;
    KeyboardLayout[] Installed();
    KeyLegend Legend(InputDescriptor key, nint layout);
}

public sealed partial class WindowsKeyboardLayoutService
{
    private readonly Dictionary<nint, string> _names = [];

    private static string? LayoutName(nint handle)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var catalog = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Keyboard Layouts");
            if (catalog == null) return null;
            var device = unchecked((uint)handle) >> 16;
            if ((device & 0xF000) != 0xF000)
            {
                using var basic = catalog.OpenSubKey(device.ToString("X8"));
                return basic?.GetValue("Layout Text") as string;
            }
            foreach (var subkey in catalog.GetSubKeyNames())
            {
                using var entry = catalog.OpenSubKey(subkey);
                if (string.Equals(entry?.GetValue("Layout Id") as string, (device & 0xFFF).ToString("X4"),
                    StringComparison.OrdinalIgnoreCase)) return entry?.GetValue("Layout Text") as string;
            }
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException) { }
        return null;
    }

    public KeyboardLayout[] Installed()
    {
        var handles = User32.KeyboardLayouts().Append(ActiveLayout).Distinct();
        return handles.Select(handle =>
        {
            if (_names.TryGetValue(handle, out var cached)) return new KeyboardLayout(handle, cached);
            string name;
            try { name = LayoutName(handle) ?? CultureInfo.GetCultureInfo((int)(handle & 0xFFFF)).DisplayName; }
            catch (CultureNotFoundException) { name = "Teclado"; }
            return new KeyboardLayout(handle, _names[handle] = $"{name} · {unchecked((uint)handle):X8}");
        }).ToArray();
    }

    public KeyLegend Legend(InputDescriptor key, nint layout)
    {
        var physical = _mapper.Physical(key, layout);
        uint scan = physical.Kind == InputKind.ScanCode ? (uint)physical.Code : 0;
        uint vk = key.Kind == InputKind.VirtualKey ? (uint)key.Code :
            _api.Map(scan | (key.Extended ? 0xE000u : 0), 3, layout);
        if (vk is 0 or > 254) return new(null, "", "", "");
        if (physical.Extended || key.Modifier != Modifier.None || scan == 0 || key.Kind == InputKind.VirtualKey)
            return new((int)vk, "", "", "", false, scan == 0 ? null : (int)scan, physical.Extended);
        bool dead = false;
        string Translate(bool shift, bool altGr)
        {
            var state = new byte[256];
            if (shift) state[16] = state[160] = 128;
            if (altGr) state[17] = state[162] = state[18] = state[165] = 128;
            var buffer = new char[16];
            // Bit 2 leaves the thread's dead-key state untouched (Windows 10 1607+).
            int count = User32.ToUnicodeEx(vk, scan, state, buffer, buffer.Length, 4, layout);
            if (count < 0) dead = true;
            return count == 0 || char.IsControl(buffer[0]) ? "" :
                new string(buffer, 0, Math.Min(Math.Abs(count), buffer.Length));
        }
        var normal = Translate(false, false);
        var upper = Translate(true, false);
        var alt = Translate(false, true);
        return new((int)vk, normal, upper == normal ? "" : upper, alt == normal ? "" : alt, dead, (int)scan);
    }
}

internal sealed partial class User32
{
    [DllImport("user32.dll")]
    private static extern int GetKeyboardLayoutList(int count, [Out] nint[]? layouts);

    internal static nint[] KeyboardLayouts()
    {
        var layouts = new nint[GetKeyboardLayoutList(0, null)];
        int read = GetKeyboardLayoutList(layouts.Length, layouts);
        return layouts.Take(read).ToArray();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, [Out] char[] chars,
        int size, uint flags, nint layout);
}
