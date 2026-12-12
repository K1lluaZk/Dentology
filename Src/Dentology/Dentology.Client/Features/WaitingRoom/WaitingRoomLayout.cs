using Dentology.Contracts.Dtos.Scheduling;

namespace Dentology.Client.Features.WaitingRoom;

/// <summary>
/// Who is waiting, who is being treated and who is still to come today, from the day's agenda.
/// Times are branch-local; <c>now</c> is the branch's local time.
/// </summary>
public static class WaitingRoomLayout
{
    /// <summary>In the waiting room, longest wait first.</summary>
    public static IReadOnlyList<AppointmentDto> Waiting(IEnumerable<AppointmentDto> appointments)
        => [.. appointments.Where(a => a.Status == "InWaitingRoom").OrderBy(a => a.CheckedInAt ?? a.Start)];

    /// <summary>In treatment, earliest start first.</summary>
    public static IReadOnlyList<AppointmentDto> InTreatment(IEnumerable<AppointmentDto> appointments)
        => [.. appointments.Where(a => a.Status == "InTreatment").OrderBy(a => a.TreatmentStartedAt ?? a.Start)];

    /// <summary>Booked or confirmed and not here yet, in time order (late ones first).</summary>
    public static IReadOnlyList<AppointmentDto> Upcoming(IEnumerable<AppointmentDto> appointments)
        => [.. appointments.Where(a => a.Status is "Scheduled" or "Confirmed").OrderBy(a => a.Start)];

    /// <summary>Whole minutes since arrival (never negative).</summary>
    public static int WaitMinutes(AppointmentDto appointment, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(appointment);
        return appointment.CheckedInAt is { } arrived ? Math.Max(0, (int)(now - arrived).TotalMinutes) : 0;
    }

    /// <summary>Whole minutes since treatment started.</summary>
    public static int TreatmentMinutes(AppointmentDto appointment, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(appointment);
        return appointment.TreatmentStartedAt is { } started ? Math.Max(0, (int)(now - started).TotalMinutes) : 0;
    }

    /// <summary>Ready for treatment: dentist and chair are set.</summary>
    public static bool IsAssigned(AppointmentDto appointment)
    {
        ArgumentNullException.ThrowIfNull(appointment);
        return appointment.DentistId is not null && appointment.ChairId is not null;
    }

    /// <summary>Case- and accent-insensitive match on the patient's name or record number.</summary>
    public static bool Matches(AppointmentDto appointment, string? search)
    {
        ArgumentNullException.ThrowIfNull(appointment);
        if (string.IsNullOrWhiteSpace(search))
        {
            return true;
        }

        var compare = LocalizationSetup.UiCulture.CompareInfo;
        const System.Globalization.CompareOptions options = System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace;
        var term = search.Trim();
        return compare.IndexOf(appointment.PatientName, term, options) >= 0
            || compare.IndexOf(appointment.PatientRecordNumber, term, options) >= 0;
    }

    /// <summary>Start of a walk-in registered now: the current 5-minute step (what the API will use).</summary>
    public static DateTime WalkInStart(DateTime now) => now.Date.AddMinutes(Math.Floor(now.TimeOfDay.TotalMinutes / 5) * 5);
}
