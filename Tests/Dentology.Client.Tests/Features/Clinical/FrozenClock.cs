namespace Dentology.Client.Tests.Features.Clinical;

/// <summary>A clock that only moves when told to; its timers fire only on <see cref="Advance"/>.</summary>
internal sealed class FrozenClock : TimeProvider
{
    private readonly List<(TimerCallback Callback, object? State)> _timers = [];

    public DateTimeOffset UtcNow { get; private set; } = new(2026, 12, 14, 14, 20, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => UtcNow;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        _timers.Add((callback, state));
        return new IdleTimer();
    }

    /// <summary>Moves the clock and fires every timer once.</summary>
    public void Advance(TimeSpan by)
    {
        UtcNow += by;
        foreach (var (callback, state) in _timers.ToList())
        {
            callback(state);
        }
    }

    private sealed class IdleTimer : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
