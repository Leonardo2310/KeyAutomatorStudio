using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.Infrastructure.Windows;
using static KeyAutomatorStudio.Core.MacroActionKind;

namespace KeyAutomatorStudio.UI.Services;

public interface IDiagnosticSurface
{
    bool Confirm(string name, string stop);
    (int X, int Y) Prepare();
    bool Allows(InputEvent input);
}

public sealed record Diagnostic(MacroDefinition Macro, MacroExecutionOptions Options)
{
    public static string[] Names { get; } = [
        "HOLA + Enter", "F15 cada 60 segundos", "Mantener H durante 5 segundos", "Combinación Shift + H",
        "Cinco botones del mouse", "Movimiento relativo y absoluto", "Teclado y mouse simultáneos",
        "Cancelar y liberar H"];
    public static Diagnostic Create(int index, int x, int y)
    {
        static TimeSpan S(double time) => TimeSpan.FromSeconds(time);
        static InputDescriptor Vk(int code) => new(InputKind.VirtualKey, code);
        static MacroAction Key(int vk, double time, double duration = .08) =>
            new(duration > 1 ? KeyHold : KeyPress, S(time), S(duration), [Vk(vk)]);
        static MacroAction Click(int button, double time) =>
            new(MouseClick, S(time), S(.09), [new(InputKind.MouseButton, button)]);
        MacroAction Center(double time) => new(MouseMove, S(time), default, DeltaX:x, DeltaY:y) { Absolute = true };
        int[] times = [0,1,3,7,9];
        MacroAction[] actions = index switch
        {
            0 => "HOLA\r".Select((c,i) => Key(c, times[i])).ToArray(),
            1 => [Key(0x7E, 0), new(Delay, default, S(60))],
            2 => [Key('H', 0, 5)],
            3 => [new(KeyCombination, default, S(.3), [Vk(0xA0),Vk('H')])],
            4 => [Center(0), ..Enumerable.Range(1,5).Select(i => Click(i, i*.65))],
            5 => [Center(0), new(MouseMove, S(.6), default, DeltaX:8), Center(1.2)],
            6 => [Center(0), Key('H', .5, 2), Click(1, .5)],
            7 => [Key('H', 0, 10)],
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };
        return new(new(Names[index], [new("Diagnóstico", actions)]), new(index == 1 ? null : 1, S(3)));
    }
}

public sealed record CaptureDevice(nint Handle, DeviceKind? Kind, string Label)
{
    public bool Supports(DeviceKind kind) => Kind == null || Kind == kind;
    public static CaptureDevice[] From(IEnumerable<InputDevice> devices) =>
        [new(0, null, "Todos los dispositivos"), ..devices.Where(d => d.Kind is DeviceKind.Keyboard or DeviceKind.Mouse)
            .Select(d => new CaptureDevice(d.Handle, d.Kind,
                $"{(d.Kind == DeviceKind.Keyboard ? "Teclado" : "Mouse")} · 0x{d.Handle:X}"))];
}
