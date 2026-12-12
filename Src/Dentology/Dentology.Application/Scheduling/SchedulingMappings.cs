using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Domain.Patients;
using Dentology.Domain.Scheduling;

namespace Dentology.Application.Scheduling;

/// <summary>What an appointment needs from other tables to become a DTO.</summary>
internal sealed record AppointmentLookups(
    IReadOnlyDictionary<Guid, Patient> Patients,
    IReadOnlyDictionary<Guid, int> AlertCounts,
    IReadOnlyDictionary<Guid, string> UserNames,
    IReadOnlyDictionary<Guid, Chair> Chairs);

internal static class SchedulingMappings
{
    public static ChairDto ToDto(this Chair chair) => new(chair.Id, chair.BranchId, chair.Name, chair.SortOrder, chair.IsActive);

    public static WorkingPeriodDto ToDto(this DentistSchedule period)
        => new(period.BranchId, period.DayOfWeek, period.StartTime, period.EndTime);

    public static IReadOnlyList<WorkingPeriodDto> PeriodsOf(Guid dentistId, IEnumerable<DentistSchedule> schedules)
        =>
        [
            .. schedules
                .Where(s => s.DentistId == dentistId)
                .OrderBy(s => (int)s.DayOfWeek == 0 ? 7 : (int)s.DayOfWeek)
                .ThenBy(s => s.StartTime)
                .Select(s => s.ToDto()),
        ];

    public static BlockedSlotDto ToDto(this BlockedSlot block, BranchClock clock)
        => new(block.Id, block.BranchId, block.ChairId, block.DentistId, clock.ToLocal(block.StartsAt), clock.ToLocal(block.EndsAt), block.Reason);

    public static AppointmentDto ToDto(this Appointment appointment, BranchClock clock, AppointmentLookups lookups)
    {
        var patient = lookups.Patients.GetValueOrDefault(appointment.PatientId);
        var chair = appointment.ChairId is { } chairId ? lookups.Chairs.GetValueOrDefault(chairId) : null;
        return new AppointmentDto(
            appointment.Id,
            Appointment.FormatNumber(appointment.Number),
            appointment.PatientId,
            patient?.FullName ?? string.Empty,
            patient is null ? string.Empty : Patient.FormatRecordNumber(patient.RecordNumber),
            patient?.Phone is { } phone ? PhoneNumber.Format(phone) : null,
            lookups.AlertCounts.GetValueOrDefault(appointment.PatientId),
            appointment.BranchId,
            appointment.DentistId,
            appointment.DentistId is { } dentistId ? lookups.UserNames.GetValueOrDefault(dentistId) : null,
            appointment.ChairId,
            chair?.Name,
            clock.ToLocal(appointment.StartsAt),
            clock.ToLocal(appointment.EndsAt),
            appointment.Reason,
            appointment.Status.ToString(),
            appointment.CancellationReason,
            appointment.IsWalkIn,
            appointment.CheckedInAt is { } checkedIn ? clock.ToLocal(checkedIn) : null,
            appointment.TreatmentStartedAt is { } started ? clock.ToLocal(started) : null,
            appointment.NoShowReason);
    }
}
