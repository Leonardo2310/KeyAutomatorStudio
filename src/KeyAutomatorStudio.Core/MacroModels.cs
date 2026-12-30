namespace KeyAutomatorStudio.Core;

public enum InputKind { VirtualKey, ScanCode, MouseButton }
public enum Modifier { None, Control, Shift, Alt, Windows }

public sealed record InputDescriptor(InputKind Kind, int Code, bool Extended = false,
    Modifier Modifier = Modifier.None)
{
    internal (InputKind Kind, int Code, bool Extended) Identity => (Kind, Code, Extended);
    public int? RecordedVirtualKey { get; init; }
    public int? RecordedScanCode { get; init; }
}

public enum MacroActionKind
{
    KeyPress, KeyHold, KeyDown, KeyUp, KeyCombination,
    MouseClick, MouseHold, MouseDown, MouseUp, MouseMove, MouseScroll, Delay, KeyRepeat
}

public sealed record MacroAction(MacroActionKind Kind, TimeSpan Start, TimeSpan Duration,
    IReadOnlyList<InputDescriptor>? Inputs = null, int DeltaX = 0, int DeltaY = 0)
{
    public bool Absolute { get; init; }
}

public sealed record MacroTrack(string Name, IReadOnlyList<MacroAction> Actions);
public sealed record MacroDefinition(string Name, IReadOnlyList<MacroTrack> Tracks);

public enum InputEventKind { Down, Up, Move, Scroll, Repeat }
public readonly record struct InputEvent(TimeSpan Offset, InputEventKind Kind,
    InputDescriptor? Input = null, int DeltaX = 0, int DeltaY = 0)
{
    public bool Absolute { get; init; }
}

public sealed record CompiledMacro(IReadOnlyList<InputEvent> Events, TimeSpan Duration);

public enum DestinationMode { SpecificWindow, Global }
public enum FocusLossPolicy { Cancel, Pause }
public enum ExecutionAccess { Allow, Pause, Cancel }

public sealed record MacroExecutionOptions(int? Cycles = 1, TimeSpan Countdown = default,
    TimeSpan BetweenCycles = default)
{
    public TimeSpan? CyclePeriod { get; init; }
    public DestinationMode Destination { get; init; }
    public FocusLossPolicy FocusLoss { get; init; }

    public TimeSpan ResolveWait(TimeSpan duration)
    {
        if (CyclePeriod is not { } period) return BetweenCycles;
        if (BetweenCycles != TimeSpan.Zero || period <= TimeSpan.Zero || period < duration)
            throw new ArgumentException("El periodo debe cubrir el ciclo completo y excluye la espera posterior.");
        return period - duration;
    }
}

public enum MacroExecutionState { Idle, Countdown, Running, Waiting, Completed, Cancelled, Failed, Paused }

public sealed record MacroProgress(MacroExecutionState State, long Cycle, int EventsSent, int EventsPerCycle)
{
    public TimeSpan ActiveElapsed { get; init; }
    public TimeSpan CycleStart { get; init; }
    public TimeSpan NextDeadline { get; init; }
}
public sealed record MacroExecutionResult(MacroExecutionState State, long CompletedCycles, Exception? Error = null);

public interface IMacroValidator
{
    void Validate(MacroDefinition macro);
}

public interface IMacroCompiler
{
    CompiledMacro Compile(MacroDefinition macro);
}

public interface IInputSimulator
{
    ValueTask SendAsync(InputEvent input, CancellationToken cancellationToken);
}

public interface IMacroExecutionEngine
{
    MacroExecutionState State { get; }
    Task<MacroExecutionResult> ExecuteAsync(MacroDefinition macro, MacroExecutionOptions? options = null,
        IProgress<MacroProgress>? progress = null, CancellationToken cancellationToken = default);
}
