using KeyAutomatorStudio.Core;

namespace KeyAutomatorStudio.Tests;

internal sealed class FakeClock : IMacroClock
{
    public TimeSpan Now { get; private set; }
    public Action? OnDelay { get; set; }
    public void Advance(TimeSpan duration) => Now += duration;
    public long GetTimestamp() => Now.Ticks;
    public TimeSpan ElapsedSince(long timestamp) => Now - TimeSpan.FromTicks(timestamp);

    public Task DelayAsync(TimeSpan delay, CancellationToken token)
    {
        OnDelay?.Invoke();
        token.ThrowIfCancellationRequested();
        Advance(delay);
        return Task.CompletedTask;
    }
}

internal sealed class FakeInputSimulator(FakeClock clock) : IInputSimulator
{
    public List<InputEvent> Events { get; } = [];
    public List<TimeSpan> Times { get; } = [];
    public Action<int>? OnSend { get; set; }

    public ValueTask SendAsync(InputEvent input, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Events.Add(input);
        Times.Add(clock.Now);
        OnSend?.Invoke(Events.Count);
        return ValueTask.CompletedTask;
    }
}

internal sealed class ProgressLog : IProgress<MacroProgress>
{
    public List<MacroProgress> Updates { get; } = [];
    public void Report(MacroProgress value) => Updates.Add(value);
}
