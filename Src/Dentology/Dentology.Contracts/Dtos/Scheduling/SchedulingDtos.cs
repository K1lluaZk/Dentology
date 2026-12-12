using System.ComponentModel.DataAnnotations;

namespace Dentology.Contracts.Dtos.Scheduling;

// Every Start/End in this file is the branch's local time (no offset), e.g. 2026-12-14T10:00:00 in
// Santo Domingo. The API converts to and from UTC with the branch's time zone.

public sealed record ChairDto(Guid Id, Guid BranchId, string Name, int SortOrder, bool IsActive);

public sealed class SaveChairRequest
{
    public Guid BranchId { get; set; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(50)]
    public string Name { get; set; } = string.Empty;

    [Range(0, 999)]
    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;
}

/// <summary>One working period of a dentist on a weekday at a branch (local time).</summary>
public sealed record WorkingPeriodDto(Guid BranchId, DayOfWeek DayOfWeek, TimeOnly Start, TimeOnly End);

/// <summary>A user with the Dentist role and the weekly hours.</summary>
public sealed record DentistDto(Guid Id, string FullName, bool IsActive, IReadOnlyList<WorkingPeriodDto> WorkingPeriods);

public sealed class SaveWorkingPeriodsRequest
{
    [Required]
    public List<WorkingPeriodDto> Periods { get; set; } = [];
}

public sealed record BlockedSlotDto(Guid Id, Guid BranchId, Guid? ChairId, Guid? DentistId, DateTime Start, DateTime End, string Reason);

/// <summary>Blocks a chair, a dentist, or the whole branch (neither).</summary>
public sealed class CreateBlockedSlotRequest
{
    public Guid BranchId { get; set; }

    public Guid? ChairId { get; set; }

    public Guid? DentistId { get; set; }

    public DateTime Start { get; set; }

    public DateTime End { get; set; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(200)]
    public string Reason { get; set; } = string.Empty;
}

public sealed record AppointmentDto(
    Guid Id,
    string Number,
    Guid PatientId,
    string PatientName,
    string PatientRecordNumber,
    string? PatientPhone,
    int PatientAlertCount,
    Guid BranchId,
    Guid DentistId,
    string DentistName,
    Guid? ChairId,
    string? ChairName,
    DateTime Start,
    DateTime End,
    string? Reason,
    string Status,
    string? CancellationReason);

public sealed class CreateAppointmentRequest
{
    public Guid PatientId { get; set; }

    public Guid BranchId { get; set; }

    public Guid DentistId { get; set; }

    public Guid? ChairId { get; set; }

    public DateTime Start { get; set; }

    [Range(5, 480)]
    public int DurationMinutes { get; set; } = 60;

    [MaxLength(200)]
    public string? Reason { get; set; }
}

/// <summary>Move: new time, length, dentist or chair (drag and drop sends the same duration).</summary>
public sealed class RescheduleAppointmentRequest
{
    public Guid DentistId { get; set; }

    public Guid? ChairId { get; set; }

    public DateTime Start { get; set; }

    [Range(5, 480)]
    public int DurationMinutes { get; set; } = 60;
}

public sealed class CancelAppointmentRequest
{
    [Required(AllowEmptyStrings = false)]
    [MaxLength(300)]
    public string Reason { get; set; } = string.Empty;
}

public sealed record BranchOptionDto(Guid Id, string Name);

public sealed record AgendaDentistDto(Guid Id, string FullName, IReadOnlyList<WorkingPeriodDto> WorkingPeriods);

/// <summary>Everything the agenda screen shows for one day at one branch. <c>Now</c> is the branch's local time.</summary>
public sealed record AgendaDto(
    DateOnly Date,
    Guid BranchId,
    DateTime Now,
    IReadOnlyList<BranchOptionDto> Branches,
    IReadOnlyList<ChairDto> Chairs,
    IReadOnlyList<AgendaDentistDto> Dentists,
    IReadOnlyList<AppointmentDto> Appointments,
    IReadOnlyList<BlockedSlotDto> Blocks);

public static class SchedulingErrorCodes
{
    public const string ChairBusy = "chair_busy";
    public const string DentistBusy = "dentist_busy";
    public const string PatientBusy = "patient_busy";
    public const string SlotBlocked = "slot_blocked";
    public const string OutsideWorkingHours = "outside_working_hours";

    /// <summary>Off the 5-minute grid, in a past day, or crossing midnight.</summary>
    public const string InvalidTime = "invalid_time";
    public const string InvalidPatient = "invalid_patient";
    public const string InvalidBranch = "invalid_branch";
    public const string InvalidDentist = "invalid_dentist";
    public const string InvalidChair = "invalid_chair";

    /// <summary>The appointment already started, finished or was cancelled.</summary>
    public const string AppointmentNotPending = "appointment_not_pending";
    public const string BlockCoversAppointments = "block_covers_appointments";
    public const string WorkingPeriodsOverlap = "working_periods_overlap";
    public const string ChairNameTaken = "chair_name_taken";
    public const string ReasonRequired = "reason_required";

    /// <summary>A dentist can only book, move or cancel their own appointments.</summary>
    public const string NotYourAppointment = "not_your_appointment";
}
