using Dentology.Domain.Identity;

namespace Dentology.Application.Common;

internal static class ClinicClock
{
    private static readonly TimeZoneInfo DefaultTimeZone = TimeZoneInfo.FindSystemTimeZoneById(Branch.DefaultTimeZoneId);

    /// <summary>Today's date in the clinic's time zone (America/Santo_Domingo until branches pick their own).</summary>
    public static DateOnly Today(TimeProvider timeProvider)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), DefaultTimeZone).DateTime);
}
