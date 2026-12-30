using KeyAutomatorStudio.Core;
using static KeyAutomatorStudio.Core.MacroActionKind;
using static KeyAutomatorStudio.Core.InputEventKind;

namespace KeyAutomatorStudio.Tests;

public class MacroEngineTests
{
    private static readonly InputDescriptor H = new(InputKind.VirtualKey, 'H');
    private static readonly InputDescriptor Ctrl = new(InputKind.ScanCode, 29, true, Modifier.Control);
    private static readonly InputDescriptor Button = new(InputKind.MouseButton, 1);
    private readonly FakeClock _clock = new();
    private readonly FakeInputSimulator _input;
    private readonly MacroExecutionEngine _engine;

    public MacroEngineTests()
    {
        _input = new(_clock);
        _engine = new(_input, _clock);
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
    private static MacroDefinition Macro(params MacroAction[] actions) => new("Test", [new("Track", actions)]);
    private static MacroDefinition Chord => Macro(new MacroAction(KeyCombination, default, Ms(30), [Ctrl, H]));

    [Theory]
    [InlineData(20, 5)]
    [InlineData(100, 30)]
    public async Task HolaEnter(int spacing, int duration)
    {
        var actions = "HOLA\r".Select((key, i) => new MacroAction(KeyPress, Ms(spacing * i),
            Ms(duration), [new(InputKind.VirtualKey, key)])).ToArray();
        var result = await _engine.ExecuteAsync(Macro(actions));
        Assert.Equal(MacroExecutionState.Completed, result.State);
        Assert.Equal("HHOOLLAA\r\r", new string(_input.Events.Select(e => (char)e.Input!.Code).ToArray()));
        Assert.Equal(Enumerable.Range(0, 10).Select(i => Ms(i / 2 * spacing + i % 2 * duration)), _input.Times);
        Assert.Equal(Enumerable.Range(0, 10).Select(i => i % 2 == 0 ? Down : Up), _input.Events.Select(e => e.Kind));
    }

    [Fact]
    public async Task AdjacentHoldsReleaseBeforeNextPressEvenInReverseDeclarationOrder()
    {
        await _engine.ExecuteAsync(Macro(new(KeyPress, Ms(50), Ms(10), [H]),
            new(KeyHold, default, Ms(50), [H]), new(KeyPress, Ms(60), default, [H])));
        Assert.Equal([Down, Up, Down, Up, Down, Up], _input.Events.Select(e => e.Kind));
        Assert.Equal([Ms(0), Ms(50), Ms(50), Ms(60), Ms(60), Ms(60)], _input.Times);
    }

    [Fact]
    public async Task CombinationReleasesInReverseOrder()
    {
        await _engine.ExecuteAsync(Chord);
        Assert.Equal([Ctrl, H, H, Ctrl], _input.Events.Select(e => e.Input));
        Assert.Equal([Down, Down, Up, Up], _input.Events.Select(e => e.Kind));
        Assert.Equal([Ms(0), Ms(0), Ms(30), Ms(30)], _input.Times);
    }

    [Fact]
    public async Task TracksOverlapWithStableTieOrder()
    {
        MacroDefinition macro = new("Mixed", [
            new("Keyboard", [new(KeyDown, default, default, [H]), new(KeyUp, Ms(40), default, [H])]),
            new("Mouse", [new(MouseHold, default, Ms(40), [Button]),
                new(MouseMove, Ms(10), default, DeltaX: -3, DeltaY: 2),
                new(MouseScroll, Ms(20), default, DeltaY: 120)])]);
        await _engine.ExecuteAsync(macro);
        Assert.Equal(new InputEvent[] {
            new(default, Down, H), new(default, Down, Button), new(Ms(10), Move, null, -3, 2),
            new(Ms(20), Scroll, null, 0, 120), new(Ms(40), Up, H), new(Ms(40), Up, Button)
        }, _input.Events);
    }

    [Fact]
    public async Task CountdownCyclesAndTrailingDelayUseAbsoluteDeadlines()
    {
        var log = new ProgressLog();
        _clock.Advance(Ms(100));
        _input.OnSend = _ => _clock.Advance(Ms(3));
        var result = await _engine.ExecuteAsync(Macro(new(MouseClick, default, Ms(10), [Button]),
            new(Delay, Ms(10), Ms(10))), new(3, Ms(5), Ms(7)), log);
        Assert.Equal(3, result.CompletedCycles);
        Assert.Equal(new[] { 105, 115, 132, 142, 159, 169 }.Select(Ms), _input.Times);
        Assert.Equal(Ms(179), _clock.Now);
        Assert.Equal(MacroExecutionState.Countdown, log.Updates.First().State);
        Assert.Equal(2, log.Updates.Count(p => p.State == MacroExecutionState.Waiting));
        Assert.Equal(new MacroProgress(MacroExecutionState.Completed, 3, 2, 2), log.Updates.Last());
    }

    [Fact]
    public async Task IndefiniteRunCanBeCancelledDuringHold()
    {
        using var source = new CancellationTokenSource();
        _input.OnSend = n => { if (n == 6) source.Cancel(); };
        var result = await _engine.ExecuteAsync(Chord, new(null), cancellationToken: source.Token);
        Assert.Equal(MacroExecutionState.Cancelled, result.State);
        Assert.Equal(1, result.CompletedCycles);
        Assert.Equal(8, _input.Events.Count);
        Assert.Equal(new InputEvent[] { new(default, Up, H), new(default, Up, Ctrl) }, _input.Events.TakeLast(2));
        Assert.Equal(Ms(30), _clock.Now);
    }

    [Fact]
    public async Task CancelDuringWaitReleasesMouseAndKeyboard()
    {
        using var source = new CancellationTokenSource();
        _clock.OnDelay = source.Cancel;
        var result = await _engine.ExecuteAsync(Macro(new(KeyDown, default, default, [H]),
            new(MouseDown, default, default, [Button]), new(MouseUp, Ms(10), default, [Button])),
            cancellationToken: source.Token);
        Assert.Equal(MacroExecutionState.Cancelled, result.State);
        Assert.Equal([H, Button, Button, H], _input.Events.Select(e => e.Input));
        Assert.Equal([Down, Down, Up, Up], _input.Events.Select(e => e.Kind));
    }

    [Fact]
    public async Task FailureDuringDownStillReleasesAllInputsAndAllowsReuse()
    {
        _input.OnSend = n => { if (n == 2) throw new IOException(); };
        var result = await _engine.ExecuteAsync(Chord);
        Assert.Equal(MacroExecutionState.Failed, result.State);
        Assert.IsType<IOException>(result.Error);
        Assert.Equal([Down, Down, Up, Up], _input.Events.Select(e => e.Kind));
        Assert.Equal([Ctrl, H, H, Ctrl], _input.Events.Select(e => e.Input));
        Assert.Equal(MacroExecutionState.Completed, (await _engine.ExecuteAsync(Chord)).State);
    }

    [Fact]
    public async Task CleanupContinuesAfterReleaseFailure()
    {
        _input.OnSend = n => { if (n is 2 or 3) throw new IOException(); };
        var result = await _engine.ExecuteAsync(Chord);
        Assert.Equal(2, Assert.IsType<AggregateException>(result.Error).InnerExceptions.Count);
        Assert.Equal(new InputEvent(default, Up, Ctrl), _input.Events.Last());
    }

    [Fact]
    public async Task UnmatchedDownIsReleasedAtEachCycleBoundary()
    {
        var macro = Macro(new(MouseDown, default, default, [Button]), new(Delay, default, Ms(5)));
        await _engine.ExecuteAsync(macro, new(2));
        Assert.Equal([Down, Up, Down, Up], _input.Events.Select(e => e.Kind));
        Assert.Equal([Ms(0), Ms(5), Ms(5), Ms(10)], _input.Times);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RejectsReentrantRun(bool separateEngine)
    {
        var other = separateEngine ? new MacroExecutionEngine(_input, _clock) : _engine;
        Task<MacroExecutionResult>? nested = null;
        _clock.OnDelay = () => nested = other.ExecuteAsync(Chord);
        Assert.Equal(MacroExecutionState.Idle, _engine.State);
        await _engine.ExecuteAsync(Chord);
        Assert.NotNull(nested);
        await Assert.ThrowsAsync<InvalidOperationException>(() => nested);
    }

    [Fact]
    public async Task RejectsConflictsBeforeSendingAnything()
    {
        MacroDefinition macro = new("Conflict", [
            new("One", [new(KeyHold, default, Ms(20), [Ctrl])]),
            new("Two", [new(KeyPress, Ms(10), Ms(5), [Ctrl with { Modifier = Modifier.None }])])]);
        await Assert.ThrowsAsync<ArgumentException>(() => _engine.ExecuteAsync(macro));
        Assert.Empty(_input.Events);
    }

    [Fact]
    public void RejectsInvalidTimingsInputsAndUnbalancedReleases()
    {
        IMacroValidator validator = new MacroCompiler();
        MacroDefinition[] invalid = [
            Macro(), Macro(new MacroAction(KeyPress, Ms(-1), default, [H])),
            Macro(new MacroAction(Delay, TimeSpan.MaxValue, Ms(1))),
            Macro(new MacroAction(KeyHold, default, default, [H])),
            Macro(new MacroAction(KeyUp, default, default, [H])),
            Macro(new MacroAction(MouseClick, default, default, [H])),
            Macro(new MacroAction(KeyCombination, default, Ms(1), [H, H])),
            Macro(new(KeyHold, default, Ms(10), [H]), new(KeyUp, Ms(2), default, [H]),
                new(KeyDown, Ms(3), default, [H]))
        ];
        foreach (var macro in invalid)
            Assert.Throws<ArgumentException>(() => validator.Validate(macro));
    }

    [Fact]
    public async Task RejectsInvalidRepetitionSettings()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _engine.ExecuteAsync(Chord, new(0)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            _engine.ExecuteAsync(Chord, new(2, BetweenCycles: TimeSpan.MaxValue)));
        var tap = Macro(new MacroAction(KeyPress, default, default, [H]));
        await Assert.ThrowsAsync<ArgumentException>(() => _engine.ExecuteAsync(tap, new(null)));
        Assert.Empty(_input.Events);
    }
}
