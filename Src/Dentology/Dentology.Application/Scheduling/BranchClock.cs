using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Domain.Identity;
using Dentology.Infrastructure.Exceptions;

namespace Dentology.Application.Scheduling;

/// <summary>Converts between a branch's wall-clock time (what the agenda shows) and UTC (what is stored).</summary>
public sealed class BranchClock
{
    private BranchClock(TimeZoneInfo timeZone) => TimeZone = timeZone;

    public TimeZoneInfo TimeZone { get; }

    public static BranchClock For(Branch branch) => new(TimeZoneInfo.FindSystemTimeZoneById(branch.TimeZoneId));

    /// <summary>The offset or kind the client sent is ignored: the value is read as the branch's local time.</summary>
    public DateTime ToUtc(DateTime local)
    {
        var wallClock = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (TimeZone.IsInvalidTime(wallClock))
        {
            throw new BusinessRuleException(SchedulingErrorCodes.InvalidTime, "That time does not exist in the branch's time zone.");
        }

        return TimeZoneInfo.ConvertTimeToUtc(wallClock, TimeZone);
    }

    public DateTime ToLocal(DateTime utc)
        => DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeZone), DateTimeKind.Unspecified);

    public DateOnly Today(TimeProvider timeProvider) => DateOnly.FromDateTime(ToLocal(timeProvider.GetUtcNow().UtcDateTime));

    /// <summary>[start, end) of the local day in UTC.</summary>
    public (DateTime From, DateTime To) DayInUtc(DateOnly date)
        => (ToUtc(date.ToDateTime(TimeOnly.MinValue)), ToUtc(date.AddDays(1).ToDateTime(TimeOnly.MinValue)));
}
