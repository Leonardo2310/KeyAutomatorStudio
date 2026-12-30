using KeyAutomatorStudio.Core;

namespace KeyAutomatorStudio.Infrastructure.Windows;

public sealed partial class WindowsKeyboardLayoutService : IKeyboardLayouts
{
    private readonly IWindowsInput _api;
    private readonly WindowsInputMapper _mapper;
    public WindowsKeyboardLayoutService() : this(new User32()) { }
    internal WindowsKeyboardLayoutService(IWindowsInput api)
    {
        _api = api;
        _mapper = new(api);
    }

    public nint ActiveLayout => _api.Layout;
    public event Action<nint>? Changed;
    internal void Notify(nint layout) => Changed?.Invoke(layout);

    public string DisplayName(InputDescriptor input)
    {
        if (input.Kind == InputKind.MouseButton) return ((MouseButtonCode)input.Code).ToString();
        var key = _mapper.Physical(input, ActiveLayout);
        if (key.Kind == InputKind.VirtualKey)
            return input.Code == 0x13 ? "Pause" : $"VK {input.Code:X2}";
        int parameter = key.Code << 16 | (key.Extended ? 1 << 24 : 0);
        var name = _api.KeyName(parameter);
        return string.IsNullOrWhiteSpace(name) ? $"Scan {key.Code:X2}" : name;
    }

    internal CapturedInput? Describe(RawPacket packet, bool includeName = true)
    {
        if (packet.Extra == INPUT.Marker || packet.Device == 0) return null;
        if (packet.Kind == DeviceKind.Mouse)
        {
            for (int bit = 0; bit < 10; bit++)
            {
                if ((packet.Flags & (1 << bit)) == 0) continue;
                InputDescriptor mouse = new(InputKind.MouseButton, bit / 2 + 1);
                return new(mouse, null, null, DisplayName(mouse), packet.Kind, packet.Device, bit % 2 == 0);
            }
            return null;
        }
        if (packet.Kind != DeviceKind.Keyboard || packet.Vk == 255 || packet.Scan == 255) return null;
        bool extended = (packet.Flags & 2) != 0;
        int vk = packet.Vk;
        if (vk is 0x10 or 0x11 or 0x12)
        {
            var side = _api.Map((uint)packet.Scan | (extended ? 0xE000u : 0), 3, ActiveLayout);
            if (side is >= 0xA0 and <= 0xA5) vk = (int)side;
        }
        var modifier = vk switch
        {
            0x10 or 0xA0 or 0xA1 => Modifier.Shift,
            0x11 or 0xA2 or 0xA3 => Modifier.Control,
            0x12 or 0xA4 or 0xA5 => Modifier.Alt,
            0x5B or 0x5C => Modifier.Windows,
            _ => Modifier.None
        };
        bool useVk = packet.Scan == 0 || vk == 0x13 || (packet.Flags & 4) != 0;
        if (useVk && vk is < 1 or > 254 || !useVk && packet.Scan > 254) return null;
        var input = useVk ? new InputDescriptor(InputKind.VirtualKey, vk, extended, modifier)
            : new InputDescriptor(InputKind.ScanCode, packet.Scan, extended, modifier);
        return new(input, vk == 0 ? null : vk, packet.Scan == 0 ? null : packet.Scan,
            includeName ? DisplayName(input) : "", packet.Kind, packet.Device, (packet.Flags & 1) == 0);
    }
}
