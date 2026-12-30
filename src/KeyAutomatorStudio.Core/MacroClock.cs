namespace KeyAutomatorStudio.Core;

public interface IMacroClock
{
    long GetTimestamp();
    TimeSpan ElapsedSince(long timestamp);
    Task DelayAsync(TimeSpan delay, CancellationToken token);
}

public sealed class MacroClock(TimeProvider provider) : IMacroClock
{
    public long GetTimestamp() => provider.GetTimestamp();
    public TimeSpan ElapsedSince(long timestamp) => provider.GetElapsedTime(timestamp);

    public Task DelayAsync(TimeSpan delay, CancellationToken token)
    {
        // Task.Delay truncates fractions of a millisecond. Recheck the deadline after waking.
        var bounded = Math.Clamp(delay.TotalMilliseconds, 1, int.MaxValue);
        return Task.Delay(TimeSpan.FromMilliseconds(bounded), provider, token);
    }
}
