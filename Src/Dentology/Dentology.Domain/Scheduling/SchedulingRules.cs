namespace Dentology.Domain.Scheduling;

public enum SchedulingConflict
{
    None,

    /// <summary>A blocked slot covers the chair, the dentist or the whole branch.</summary>
    Blocked,

    /// <summary>The dentist does not work then at this branch.</summary>
    OutsideWorkingHours,

    ChairBusy,
    DentistBusy,

    /// <summary>The patient already has an appointment then (at any branch).</summary>
    PatientBusy,
}

/// <summary>The appointment being placed. <see cref="AppointmentId"/> is set when moving an existing one.</summary>
public sealed record AppointmentSlot(
    Guid? AppointmentId,
    Guid PatientId,
    Guid BranchId,
    Guid? DentistId,
    Guid? ChairId,
    DateTime StartsAt,
    DateTime EndsAt);

/// <summary>The first rule the slot breaks, and the appointment or block it collides with.</summary>
public sealed record SchedulingCheck(SchedulingConflict Conflict, Guid? WithId = null)
{
    public static readonly SchedulingCheck Ok = new(SchedulingConflict.None);

    public bool IsOk => Conflict == SchedulingConflict.None;
}

/// <summary>
/// No double booking (work plan §13, Sprint 4). Pure: the caller loads the appointments, blocks and
/// working hours around the slot and asks whether it is free.
/// </summary>
public static class SchedulingRules
{
    /// <summary>
    /// Checks, in this order: blocked slots, the dentist's working hours (only when the dentist has any
    /// schedule at all, so a new clinic can book before setting hours), then overlaps on the chair, the
    /// dentist and the patient with appointments that still hold their time.
    /// </summary>
    public static SchedulingCheck Check(
        AppointmentSlot slot,
        IEnumerable<Appointment> appointments,
        IEnumerable<BlockedSlot> blocks,
        IReadOnlyCollection<DentistSchedule> dentistSchedules,
        TimeZoneInfo branchTimeZone)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentNullException.ThrowIfNull(appointments);
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(dentistSchedules);
        ArgumentNullException.ThrowIfNull(branchTimeZone);
        _ = new TimeRange(slot.StartsAt, slot.EndsAt);

        var block = blocks.FirstOrDefault(b => b.Blocks(slot.BranchId, slot.ChairId, slot.DentistId, slot.StartsAt, slot.EndsAt));
        if (block is not null)
        {
            return new SchedulingCheck(SchedulingConflict.Blocked, block.Id);
        }

        if (!WithinWorkingHours(slot, dentistSchedules, branchTimeZone))
        {
            return new SchedulingCheck(SchedulingConflict.OutsideWorkingHours);
        }

        var others = appointments
            .Where(a => a.Id != slot.AppointmentId && a.Status.HoldsTime() && a.StartsAt < slot.EndsAt && slot.StartsAt < a.EndsAt)
            .ToList();

        var chair = slot.ChairId is null ? null : others.FirstOrDefault(a => a.ChairId == slot.ChairId);
        if (chair is not null)
        {
            return new SchedulingCheck(SchedulingConflict.ChairBusy, chair.Id);
        }

        var dentist = slot.DentistId is null ? null : others.FirstOrDefault(a => a.DentistId == slot.DentistId);
        if (dentist is not null)
        {
            return new SchedulingCheck(SchedulingConflict.DentistBusy, dentist.Id);
        }

        var patient = others.FirstOrDefault(a => a.PatientId == slot.PatientId);
        return patient is not null ? new SchedulingCheck(SchedulingConflict.PatientBusy, patient.Id) : SchedulingCheck.Ok;
    }

    /// <summary>Appointments still holding their time that a new block would cover (blocking them is refused).</summary>
    public static IReadOnlyList<Appointment> CoveredBy(BlockedSlot block, IEnumerable<Appointment> appointments)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(appointments);
        return [.. appointments.Where(a => a.Status.HoldsTime() && block.Blocks(a.BranchId, a.ChairId, a.DentistId, a.StartsAt, a.EndsAt))];
    }

    private static bool WithinWorkingHours(AppointmentSlot slot, IReadOnlyCollection<DentistSchedule> schedules, TimeZoneInfo zone)
    {
        if (slot.DentistId is null)
        {
            return true;
        }

        var mine = schedules.Where(s => s.DentistId == slot.DentistId).ToList();
        if (mine.Count == 0)
        {
            return true;
        }

        // An appointment stays within one local day.
        var start = TimeZoneInfo.ConvertTimeFromUtc(slot.StartsAt, zone);
        var end = TimeZoneInfo.ConvertTimeFromUtc(slot.EndsAt, zone);
        if (end.Date != start.Date)
        {
            return false;
        }

        var startTime = TimeOnly.FromDateTime(start);
        var endTime = TimeOnly.FromDateTime(end);
        return mine.Any(s => s.BranchId == slot.BranchId
            && s.DayOfWeek == start.DayOfWeek
            && s.StartTime <= startTime
            && endTime <= s.EndTime);
    }
}
