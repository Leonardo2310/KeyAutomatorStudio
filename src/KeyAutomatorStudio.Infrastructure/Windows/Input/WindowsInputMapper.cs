using KeyAutomatorStudio.Core;

namespace KeyAutomatorStudio.Infrastructure.Windows;

public enum MouseButtonCode { Left = 1, Right, Middle, X1, X2 }

public sealed class WindowsInputMapper
{
    private readonly IWindowsInput _api;
    public WindowsInputMapper() : this(new User32()) { }
    internal WindowsInputMapper(IWindowsInput api) => _api = api;

    public InputDescriptor Physical(InputDescriptor input, nint layout)
    {
        if (input.Kind == InputKind.MouseButton)
        {
            if (input.Code is < 1 or > 5) throw new ArgumentOutOfRangeException(nameof(input));
            return input;
        }
        if (input.Code is < 1 or > 0xFE) throw new ArgumentOutOfRangeException(nameof(input));
        if (input.Kind == InputKind.ScanCode) return input;
        if (input.Kind != InputKind.VirtualKey) throw new ArgumentException(nameof(input));
        if (input.Code == 0x13) return input; // Pause uses E1, not E0.
        uint scan = _api.Map((uint)input.Code, 4, layout); // MAPVK_VK_TO_VSC_EX
        if ((scan & 255) == 0 || scan >> 8 == 0xE1) return input;
        bool extended = input.Extended || scan >> 8 == 0xE0 || input.Code is 0xA3 or 0xA5 or 0x2C;
        return new(InputKind.ScanCode, (int)(scan & 255), extended, input.Modifier);
    }

    internal INPUT[] Map(InputEvent e, nint layout)
    {
        if (e.Kind == InputEventKind.Move)
        {
            if (!e.Absolute) return [INPUT.Mouse(MouseFlags.Move, 0, e.DeltaX, e.DeltaY)];
            var (x, y) = _api.Desktop.Normalize(e.DeltaX, e.DeltaY);
            return [INPUT.Mouse(MouseFlags.Move | MouseFlags.Absolute | MouseFlags.VirtualDesktop, 0, x, y)];
        }
        if (e.Kind == InputEventKind.Scroll)
        {
            var events = new List<INPUT>(2);
            if (e.DeltaY != 0) events.Add(INPUT.Mouse(MouseFlags.Wheel, e.DeltaY));
            if (e.DeltaX != 0) events.Add(INPUT.Mouse(MouseFlags.HorizontalWheel, e.DeltaX));
            return events.ToArray();
        }

        var input = e.Input ?? throw new ArgumentException(nameof(e));
        var physical = Physical(input, layout);
        bool up = e.Kind == InputEventKind.Up;
        if (input.Kind == InputKind.MouseButton)
        {
            var button = (MouseButtonCode)input.Code;
            var flags = button switch
            {
                MouseButtonCode.Left => up ? MouseFlags.LeftUp : MouseFlags.LeftDown,
                MouseButtonCode.Right => up ? MouseFlags.RightUp : MouseFlags.RightDown,
                MouseButtonCode.Middle => up ? MouseFlags.MiddleUp : MouseFlags.MiddleDown,
                _ => up ? MouseFlags.XUp : MouseFlags.XDown
            };
            return [INPUT.Mouse(flags, Math.Max(0, input.Code - 3))];
        }
        var keyFlags = (up ? KeyFlags.Up : 0) | (physical.Extended ? KeyFlags.Extended : 0);
        return input.Kind == InputKind.ScanCode
            ? [INPUT.Key(0, (ushort)input.Code, keyFlags | KeyFlags.Scan)]
            : [INPUT.Key((ushort)input.Code, 0, keyFlags)];
    }
}

internal sealed class WindowsCompiler(WindowsInputMapper mapper, nint layout) : IMacroCompiler
{
    public CompiledMacro Compile(MacroDefinition macro)
    {
        // Validate physical aliases as well as the original identifiers.
        var compiler = new MacroCompiler();
        var plan = compiler.Compile(macro);
        compiler.Validate(macro with
        {
            Tracks = macro.Tracks.Select(track => track with
            {
                Actions = track.Actions.Select(a => a with
                {
                    Inputs = a.Inputs?.Select(i => mapper.Physical(i, layout)).ToArray()
                }).ToArray()
            }).ToArray()
        });
        return plan;
    }
}
