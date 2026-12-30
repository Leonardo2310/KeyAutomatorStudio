namespace KeyAutomatorStudio.Core;

public sealed class MacroCompiler : IMacroCompiler, IMacroValidator
{
    public void Validate(MacroDefinition macro) => Compile(macro);

    public CompiledMacro Compile(MacroDefinition macro)
    {
        ArgumentNullException.ThrowIfNull(macro);
        ArgumentNullException.ThrowIfNull(macro.Tracks);
        var pending = new List<(InputEvent Event, int Priority, bool Explicit)>();
        var duration = TimeSpan.Zero;
        bool hasActions = false;
        foreach (var track in macro.Tracks)
        {
            ArgumentNullException.ThrowIfNull(track?.Actions);
            foreach (var action in track.Actions)
            {
                ArgumentNullException.ThrowIfNull(action);
                var inputs = action.Inputs?.ToArray() ?? [];
                Check(action, inputs);
                hasActions = true;
                var end = action.Start + action.Duration;
                if (end > duration) duration = end;

                switch (action.Kind)
                {
                    case MacroActionKind.Delay:
                        break;
                    case MacroActionKind.MouseMove:
                    case MacroActionKind.MouseScroll:
                        var kind = action.Kind == MacroActionKind.MouseMove ? InputEventKind.Move : InputEventKind.Scroll;
                        pending.Add((new(action.Start, kind, null, action.DeltaX, action.DeltaY)
                            { Absolute = action.Absolute }, 1, false));
                        break;
                    case MacroActionKind.KeyUp:
                    case MacroActionKind.MouseUp:
                        pending.Add((new(action.Start, InputEventKind.Up, inputs[0]), 0, true));
                        break;
                    case MacroActionKind.KeyDown:
                    case MacroActionKind.MouseDown:
                        pending.Add((new(action.Start, InputEventKind.Down, inputs[0]), 1, true));
                        break;
                    case MacroActionKind.KeyRepeat:
                        pending.Add((new(action.Start, InputEventKind.Repeat, inputs[0]), 1, false));
                        break;
                    default:
                        foreach (var input in inputs)
                            pending.Add((new(action.Start, InputEventKind.Down, input), 1, false));
                        // Keep instantaneous taps together, including their releases.
                        for (int i = inputs.Length - 1; i >= 0; i--)
                            pending.Add((new(end, InputEventKind.Up, inputs[i]), end == action.Start ? 1 : 0, false));
                        break;
                }
            }
        }

        if (!hasActions) throw new ArgumentException("La macro no contiene acciones.");
        var ordered = pending.OrderBy(p => p.Event.Offset).ThenBy(p => p.Priority)
            .ToArray();

        var held = new Dictionary<(InputKind, int, bool), bool>();
        foreach (var (e, _, isExplicit) in ordered)
        {
            if (e.Input is not { } input) continue;
            if (e.Kind == InputEventKind.Repeat && held.ContainsKey(input.Identity)) continue;
            bool valid = e.Kind == InputEventKind.Down
                ? held.TryAdd(input.Identity, isExplicit)
                : held.Remove(input.Identity, out var owner) && owner == isExplicit;
            if (!valid)
                throw new ArgumentException($"Conflicto en {e.Offset} para {input} ({e.Kind}).");
        }

        return new(Array.AsReadOnly(ordered.Select(p => p.Event).ToArray()), duration);
    }

    private static void Check(MacroAction action, InputDescriptor[] inputs)
    {
        var kind = action.Kind;
        if (!Enum.IsDefined(kind) || action.Start < TimeSpan.Zero || action.Duration < TimeSpan.Zero ||
            action.Start > TimeSpan.MaxValue - action.Duration)
            throw new ArgumentException($"Acción o tiempo inválido para {kind}.");

        bool motion = kind is MacroActionKind.MouseMove or MacroActionKind.MouseScroll;
        bool mouse = kind is MacroActionKind.MouseClick or MacroActionKind.MouseHold
            or MacroActionKind.MouseDown or MacroActionKind.MouseUp;
        bool hold = kind is MacroActionKind.MouseHold or MacroActionKind.KeyHold;
        bool instant = motion || kind is MacroActionKind.MouseDown or MacroActionKind.MouseUp
            or MacroActionKind.KeyDown or MacroActionKind.KeyUp or MacroActionKind.KeyRepeat;

        if ((instant && action.Duration != TimeSpan.Zero) || (hold && action.Duration == TimeSpan.Zero))
            throw new ArgumentException($"Duración inválida para {kind}.");
        if ((action.Absolute && kind != MacroActionKind.MouseMove) ||
            motion != (action.Absolute || action.DeltaX != 0 || action.DeltaY != 0))
            throw new ArgumentException($"Desplazamiento inválido para {kind}.");

        int count = motion || kind == MacroActionKind.Delay ? 0 : 1;
        if (kind == MacroActionKind.KeyCombination ? inputs.Length < 2 : inputs.Length != count)
            throw new ArgumentException($"Cantidad de entradas inválida para {kind}.");

        foreach (var input in inputs)
        {
            if (input is null || !Enum.IsDefined(input.Kind) || !Enum.IsDefined(input.Modifier) ||
                input.Code < 0 || mouse != (input.Kind == InputKind.MouseButton) ||
                (mouse && (input.Extended || input.Modifier != Modifier.None)))
                throw new ArgumentException($"Entrada inválida para {kind}.");
        }
    }
}

