using System.Globalization;
using KeyAutomatorStudio.Core;
using static KeyAutomatorStudio.Core.MacroActionKind;

namespace KeyAutomatorStudio.UI.Services;

public static class EditorTime
{
    public static string ActionName(MacroActionKind kind) => kind switch
    {
        KeyPress => "Pulsar tecla", KeyHold => "Mantener tecla", KeyDown => "Presionar tecla",
        KeyUp => "Soltar tecla", KeyCombination => "Combinación de teclas",
        MouseClick => "Clic", MouseHold => "Mantener botón", MouseDown => "Presionar botón",
        MouseUp => "Soltar botón", MouseMove => "Mover cursor", MouseScroll => "Desplazar rueda",
        Delay => "Esperar", KeyRepeat => "Repetir tecla sostenida", _ => "Acción"
    };

    public static string[] Units { get; } = ["ms", "s", "min", "h"];
    private static readonly long[] Factors = [TimeSpan.TicksPerMillisecond, TimeSpan.TicksPerSecond,
        TimeSpan.TicksPerMinute, TimeSpan.TicksPerHour];

    public static TimeSpan Parse(string value, int unit)
    {
        if (unit < 0 || !decimal.TryParse(value.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var number) || number > TimeSpan.MaxValue.Ticks/(decimal)Factors[unit])
            throw new ArgumentException("Introduce un tiempo positivo o cero dentro del rango permitido.");
        return TimeSpan.FromTicks((long)decimal.Round(number * Factors[unit]));
    }

    public static string Format(TimeSpan time, int unit) =>
        (time.Ticks / (decimal)Factors[unit]).ToString("0.##############", CultureInfo.InvariantCulture);

    public static string Describe(InputDescriptor id) => id.Kind switch
    {
        InputKind.MouseButton => id.Code switch { 1 => "Izquierdo", 2 => "Derecho", 3 => "Central", _ => $"X{id.Code-3}" },
        InputKind.ScanCode => $"SC {(id.Extended ? "E0 " : "")}{id.Code:X2}",
        _ => id.Code switch
        {
            >= 65 and <= 90 or >= 48 and <= 57 => ((char)id.Code).ToString(),
            >= 112 and <= 135 => $"F{id.Code-111}",
            13 => id.Extended ? "Enter num." : "Enter", 160 => "Shift izq.", 162 => "Ctrl izq.",
            _ => $"VK {id.Code:X2}"
        }
    };

    public static string Label(MacroAction a) => a.Kind switch
    {
        Delay => "Espera",
        MouseMove or MouseScroll => $"{(a.Absolute ? "Abs." : a.Kind == MouseMove ? "Rel." : "Rueda")} ({a.DeltaX}, {a.DeltaY})",
        _ => string.Join(" + ", (a.Inputs ?? []).Select(Describe))
    };
}

public static class MacroSamples
{
    public static MacroDefinition Empty(string name) => new(name,[new("Teclado",[])]);
    public static MacroDefinition[] Create()
    {
        var hello = Diagnostic.Create(0,0,0).Macro;
        var hold = Diagnostic.Create(2,0,0).Macro;
        return [
            new("HOLA + Enter", [hello.Tracks[0] with { Name="Teclado" }]),
            new("F15 cada minuto", [new("Teclado", [new(KeyPress,default,TimeSpan.FromMilliseconds(50),
                [new(InputKind.VirtualKey,126)])])]),
            new("Mantener H · 5 s", [hold.Tracks[0] with { Name="Teclado" }]),
            new("Ctrl + Shift + S", [new("Atajo", [new(KeyCombination,default,TimeSpan.FromMilliseconds(200),
                [new(InputKind.VirtualKey,162), new(InputKind.VirtualKey,160), new(InputKind.VirtualKey,83)])])]),
            new("Teclado y mouse", [
                new("Teclado", [new(KeyHold,default,TimeSpan.FromSeconds(3),[new(InputKind.VirtualKey,72)]),
                    new(KeyPress,TimeSpan.FromSeconds(4),TimeSpan.FromMilliseconds(120),[new(InputKind.VirtualKey,13)])]),
                new("Mouse", [new(MouseHold,TimeSpan.FromSeconds(1),TimeSpan.FromSeconds(1.5),[new(InputKind.MouseButton,1)]),
                    new(MouseClick,TimeSpan.FromSeconds(3.5),TimeSpan.FromMilliseconds(100),[new(InputKind.MouseButton,2)])])])
        ];
    }
}
