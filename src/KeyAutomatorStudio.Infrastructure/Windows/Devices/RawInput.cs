using System.ComponentModel;
using System.Runtime.InteropServices;

namespace KeyAutomatorStudio.Infrastructure.Windows;

public enum DeviceKind : uint { Mouse, Keyboard, Hid }
public sealed record InputDevice(nint Handle, DeviceKind Kind, string? Path, uint? Buttons = null,
    uint? Keys = null, uint? Vendor = null, uint? Product = null, ushort? UsagePage = null, ushort? Usage = null);

internal readonly record struct RawPacket(nint Device, DeviceKind Kind, ushort Flags,
    ushort Scan, ushort Vk, uint Extra, int X = 0, int Y = 0, short Wheel = 0, bool Absolute = false);

internal interface IRawInput
{
    IReadOnlyList<InputDevice> Devices();
    void RegisterDevices(nint window, bool remove, bool recording = false);
    bool Sensitive(bool checkTitle = false);
    (int X, int Y) Cursor();
    RawPacket? Read(nint handle);
}

internal sealed partial class User32 : IRawInput
{
    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceEntry { public nint Handle; public DeviceKind Kind; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Registration { public ushort Page, Usage; public uint Flags; public nint Target; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Header { public DeviceKind Kind; public uint Size; public nint Device, Param; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputDeviceList([Out] DeviceEntry[]? list, ref uint count, uint size);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputDeviceInfoW(nint device, uint command, [In, Out] byte[]? data, ref uint size);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(Registration[] devices, uint count, uint size);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(nint input, uint command, [Out] byte[] data, ref uint size, uint header);

    public IReadOnlyList<InputDevice> Devices()
    {
        uint size = (uint)Marshal.SizeOf<DeviceEntry>();
        for (int attempt = 0; attempt < 3; attempt++)
        {
            uint count = 0;
            if (GetRawInputDeviceList(null, ref count, size) == uint.MaxValue)
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            if (count == 0) return [];
            var entries = new DeviceEntry[count];
            var received = GetRawInputDeviceList(entries, ref count, size);
            if (received != uint.MaxValue) return entries.Take((int)received).Select(Describe).ToArray();
            int error = Marshal.GetLastPInvokeError();
            if (error != 122) throw new Win32Exception(error);
        }
        throw new Win32Exception(122);
    }

    private static InputDevice Describe(DeviceEntry entry)
    {
        uint chars = 0;
        string? path = null;
        const uint name = 0x20000007, info = 0x2000000B;
        if (GetRawInputDeviceInfoW(entry.Handle, name, null, ref chars) != uint.MaxValue && chars > 0)
        {
            var bytes = new byte[checked(chars * 2)];
            if (GetRawInputDeviceInfoW(entry.Handle, name, bytes, ref chars) != uint.MaxValue)
                path = System.Text.Encoding.Unicode.GetString(bytes).TrimEnd('\0');
        }
        // RID_DEVICE_INFO contains an 8-byte header and a union of at most six DWORDs.
        var data = new byte[32];
        uint length = (uint)data.Length;
        BitConverter.TryWriteBytes(data, length);
        var device = new InputDevice(entry.Handle, entry.Kind, path);
        if (GetRawInputDeviceInfoW(entry.Handle, info, data, ref length) == uint.MaxValue) return device;
        return entry.Kind switch
        {
            DeviceKind.Mouse => device with { Buttons = BitConverter.ToUInt32(data, 12) },
            DeviceKind.Keyboard => device with { Keys = BitConverter.ToUInt32(data, 28) },
            _ => device with { Vendor = BitConverter.ToUInt32(data, 8), Product = BitConverter.ToUInt32(data, 12),
                UsagePage = BitConverter.ToUInt16(data, 20), Usage = BitConverter.ToUInt16(data, 22) }
        };
    }

    public void RegisterDevices(nint window, bool remove, bool recording = false)
    {
        Registration Make(ushort usage) => new() { Page = 1, Usage = usage,
            Flags = remove ? 1u : recording ? 0x2100u : 0x2000u, Target = remove ? 0 : window };
        if (!RegisterRawInputDevices([Make(2), Make(6)], 2, (uint)Marshal.SizeOf<Registration>()))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    public RawPacket? Read(nint handle)
    {
        int offset = Marshal.SizeOf<Header>();
        var bytes = new byte[offset + 24]; // maximum of RAWMOUSE and RAWKEYBOARD
        uint size = (uint)bytes.Length;
        uint read = GetRawInputData(handle, 0x10000003, bytes, ref size, (uint)offset);
        if (read == uint.MaxValue || read < offset) return null;
        var h = MemoryMarshal.Read<Header>(bytes);
        return Decode(h.Kind, h.Device, bytes.AsSpan(offset, (int)read - offset));
    }

    internal static RawPacket? Decode(DeviceKind kind, nint device, ReadOnlySpan<byte> data) => kind switch
    {
        DeviceKind.Keyboard when data.Length >= 16 => new(device, kind, BitConverter.ToUInt16(data[2..]),
            BitConverter.ToUInt16(data), BitConverter.ToUInt16(data[6..]), BitConverter.ToUInt32(data[12..])),
        DeviceKind.Mouse when data.Length >= 24 => new(device, kind, BitConverter.ToUInt16(data[4..]),
            0, 0, BitConverter.ToUInt32(data[20..]), BitConverter.ToInt32(data[12..]),
            BitConverter.ToInt32(data[16..]), BitConverter.ToInt16(data[6..]), (data[0]&1)!=0),
        _ => null
    };
}
