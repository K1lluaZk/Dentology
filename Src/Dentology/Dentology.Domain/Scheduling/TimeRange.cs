namespace Dentology.Domain.Scheduling;

/// <summary>A half-open UTC interval [StartsAt, EndsAt): back-to-back ranges do not overlap.</summary>
public readonly record struct TimeRange
{
    public TimeRange(DateTime startsAt, DateTime endsAt)
    {
        if (startsAt.Kind != DateTimeKind.Utc || endsAt.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Times must be in UTC.");
        }

        if (endsAt <= startsAt)
        {
            throw new ArgumentException("The end must be after the start.", nameof(endsAt));
        }

        StartsAt = startsAt;
        EndsAt = endsAt;
    }

    public DateTime StartsAt { get; }

    public DateTime EndsAt { get; }

    public TimeSpan Duration => EndsAt - StartsAt;

    public bool Overlaps(DateTime startsAt, DateTime endsAt) => StartsAt < endsAt && startsAt < EndsAt;
}
