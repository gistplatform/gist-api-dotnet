namespace Gist.Api.Tests.TestSupport;

internal sealed class FixedTimeProvider : TimeProvider
{
    private readonly Func<DateTimeOffset> _now;

    internal FixedTimeProvider(Func<DateTimeOffset> now)
    {
        _now = now;
    }

    public override DateTimeOffset GetUtcNow() => _now();
}

internal sealed class TestHooks
{
    internal List<double> Pauses { get; } = [];

    internal DateTimeOffset Now { get; set; } = DateTimeOffset.FromUnixTimeSeconds(1800000000);

    internal double Jitter { get; set; } = 0.12;

    internal Func<TimeSpan, CancellationToken, ValueTask>? DelayOverride { get; set; }

    internal TransportHooks Build()
    {
        return new TransportHooks
        {
            Clock = new FixedTimeProvider(() => Now),
            DelayAsync = DelayOverride ?? RecordPauseAsync,
            NextJitter = () => Jitter,
        };
    }

    private ValueTask RecordPauseAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (Pauses)
        {
            Pauses.Add(delay.TotalSeconds);
        }

        return ValueTask.CompletedTask;
    }
}
