using System.Runtime.CompilerServices;

namespace KeyAutomatorStudio.Core;

public sealed class MacroExecutionEngine(IInputSimulator simulator, IMacroClock? clock = null,
    IMacroCompiler? compiler = null, Func<InputEvent?, ExecutionAccess>? access = null) : IMacroExecutionEngine
{
    private readonly IMacroClock _clock = clock ?? new MacroClock(TimeProvider.System);
    private readonly IMacroCompiler _compiler = compiler ?? new MacroCompiler();
    private static readonly ConditionalWeakTable<IInputSimulator, SemaphoreSlim> Gates = new();
    private readonly SemaphoreSlim _gate = Gates.GetValue(simulator, _ => new SemaphoreSlim(1, 1));
    private volatile MacroExecutionState _state;
    public MacroExecutionState State => _state;

    public async Task<MacroExecutionResult> ExecuteAsync(MacroDefinition macro,
        MacroExecutionOptions? options = null, IProgress<MacroProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!_gate.Wait(0))
            throw new InvalidOperationException("Ya hay una macro en ejecución.");

        try
        {
            options ??= new();
            if (options.Cycles is <= 0 || options.Countdown < TimeSpan.Zero || options.BetweenCycles < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(options));

            var plan = _compiler.Compile(macro);
            options = options with { BetweenCycles = options.ResolveWait(plan.Duration), CyclePeriod = null };
            long cycles = options.Cycles ?? 1;
            Int128 ticks = options.Countdown.Ticks + (Int128)plan.Duration.Ticks * cycles
                + (Int128)options.BetweenCycles.Ticks * (cycles - 1);
            if (ticks > TimeSpan.MaxValue.Ticks)
                throw new ArgumentOutOfRangeException(nameof(options), "Duración total fuera de rango.");
            if (options.Cycles is null && plan.Duration == TimeSpan.Zero && options.BetweenCycles == TimeSpan.Zero)
                throw new ArgumentException("La repetición indefinida requiere un intervalo positivo.");

            return await RunAsync(plan, options, progress, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<MacroExecutionResult> RunAsync(CompiledMacro plan, MacroExecutionOptions options,
        IProgress<MacroProgress>? progress, CancellationToken token)
    {
        long completed = 0, cycle = 1;
        int sent = 0;
        var held = new List<InputDescriptor>();
        var errors = new List<Exception>();
        var outcome = MacroExecutionState.Completed;
        var origin = _clock.GetTimestamp();
        var paused = TimeSpan.Zero;
        var start = options.Countdown;
        var interrupted = new HashSet<(InputKind, int, bool)>();
        var poll = TimeSpan.FromMilliseconds(50);
        TimeSpan ActiveTime() => _clock.ElapsedSince(origin) - paused;

        void Report(MacroExecutionState state, TimeSpan? frozen = null, TimeSpan? pendingDeadline = null)
        {
            _state = state;
            if (progress == null) return;
            var update = new MacroProgress(state, cycle, sent, plan.Events.Count);
            if (state is MacroExecutionState.Countdown or MacroExecutionState.Waiting or
                MacroExecutionState.Paused or MacroExecutionState.Running)
            {
                var next = state is MacroExecutionState.Countdown or MacroExecutionState.Waiting
                    ? start : start + (sent < plan.Events.Count ? plan.Events[sent].Offset : plan.Duration);
                update = update with { ActiveElapsed = frozen ?? ActiveTime(), CycleStart = start,
                    NextDeadline = pendingDeadline ?? next };
            }
            progress.Report(update);
        }

        async Task<bool> WaitForAsync(TimeSpan deadline, InputEvent? input = null)
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var now = ActiveTime();
                var remaining = deadline - now;
                // The initial countdown gives the user time to activate the chosen window.
                if (access != null && now >= options.Countdown)
                {
                    var permission = access(remaining <= TimeSpan.Zero ? input : null);
                    if (permission == ExecutionAccess.Cancel) return false;
                    if (permission == ExecutionAccess.Pause)
                    {
                        var resume = _state;
                        var frozen = now < deadline ? now : deadline;
                        foreach (var id in held) interrupted.Add(id.Identity);
                        await ReleaseAsync(held, errors, frozen).ConfigureAwait(false);
                        if (errors.Count != 0) return false;
                        Report(MacroExecutionState.Paused, frozen, deadline);
                        do
                        {
                            await _clock.DelayAsync(poll, token).ConfigureAwait(false);
                            token.ThrowIfCancellationRequested();
                            permission = access(null);
                        } while (permission == ExecutionAccess.Pause);
                        if (permission != ExecutionAccess.Allow) return false;
                        paused = _clock.ElapsedSince(origin) - frozen;
                        Report(resume);
                        continue;
                    }
                }
                if (remaining <= TimeSpan.Zero) return true;
                var delay = access != null && now >= options.Countdown && remaining > poll ? poll : remaining;
                await _clock.DelayAsync(delay, token).ConfigureAwait(false);
            }
        }

        try
        {
            if (start > TimeSpan.Zero) Report(MacroExecutionState.Countdown);
            while (true)
            {
                if (!await WaitForAsync(start).ConfigureAwait(false)) { outcome = MacroExecutionState.Cancelled; break; }
                sent = 0;
                cycle = completed + 1;
                interrupted.Clear();
                Report(MacroExecutionState.Running);
                foreach (var e in plan.Events)
                {
                    if (!await WaitForAsync(start + e.Offset, e).ConfigureAwait(false))
                    {
                        outcome = MacroExecutionState.Cancelled;
                        break;
                    }
                    // Paused holds end early. Replaying a down could type twice or click again.
                    if (e.Input is { } id && interrupted.Contains(id.Identity))
                    {
                        if (e.Kind != InputEventKind.Repeat) interrupted.Remove(id.Identity);
                        if (e.Kind is InputEventKind.Up or InputEventKind.Repeat)
                        {
                            sent++;
                            Report(MacroExecutionState.Running);
                            continue;
                        }
                    }
                    // A simulator may throw after applying a Down.
                    if (e.Kind == InputEventKind.Down) held.Add(e.Input!);
                    await simulator.SendAsync(e, token).ConfigureAwait(false);
                    if (e.Kind == InputEventKind.Up)
                        held.RemoveAll(i => i.Identity == e.Input!.Identity);
                    sent++;
                    Report(MacroExecutionState.Running);
                }

                if (outcome == MacroExecutionState.Cancelled) break;
                var end = start + plan.Duration;
                if (!await WaitForAsync(end).ConfigureAwait(false)) { outcome = MacroExecutionState.Cancelled; break; }
                await ReleaseAsync(held, errors, plan.Duration).ConfigureAwait(false);
                if (errors.Count != 0) break;
                token.ThrowIfCancellationRequested();
                completed++;
                if (completed == options.Cycles) break;
                start = end + options.BetweenCycles;
                if (options.BetweenCycles > TimeSpan.Zero) Report(MacroExecutionState.Waiting);
                // Yield even if all deadlines have already passed.
                await Task.Yield();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            outcome = MacroExecutionState.Cancelled;
        }
        catch (Exception ex)
        {
            errors.Add(ex);
        }
        finally
        {
            await ReleaseAsync(held, errors, TimeSpan.Zero).ConfigureAwait(false);
        }

        if (errors.Count > 0) outcome = MacroExecutionState.Failed;
        Report(outcome);
        return new(outcome, completed, errors.Count switch
        {
            0 => null,
            1 => errors[0],
            _ => new AggregateException(errors)
        });
    }

    private async Task ReleaseAsync(List<InputDescriptor> held, List<Exception> errors, TimeSpan offset)
    {
        for (int i = held.Count - 1; i >= 0; i--)
        {
            try
            {
                await simulator.SendAsync(new(offset, InputEventKind.Up, held[i]), CancellationToken.None)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                errors.Add(ex);
            }
        }
        held.Clear();
    }

}
