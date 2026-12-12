using Dentology.Domain.Clinical;
using Dentology.Domain.Core;
using Dentology.Domain.StateMachines;

namespace Dentology.Domain.Scheduling;

/// <summary>
/// Cita. Times are UTC. The chair may stay empty until treatment starts, and a walk-in may have no
/// dentist yet (docs/decisions.md); whether the slot is free is checked by <see cref="SchedulingRules"/>
/// before saving. Every status change goes through <see cref="AppointmentStateMachine"/> and returns the
/// <see cref="AppointmentStatusHistory"/> row the caller stores.
/// </summary>
public sealed class Appointment : BaseEntity, IAuditedEntity
{
    public const int ReasonMaxLength = 200;
    public const int CancellationReasonMaxLength = 300;

    /// <summary>Longest appointment accepted.</summary>
    public static readonly TimeSpan MaxDuration = TimeSpan.FromHours(8);

    /// <summary>Times fall on a 5-minute grid.</summary>
    public const int MinuteStep = 5;

    private Appointment()
    {
    }

    /// <summary>Books an appointment (status Scheduled).</summary>
    public Appointment(int number, Guid patientId, Guid branchId, Guid dentistId, Guid? chairId, DateTime startsAt, DateTime endsAt, string? reason)
        : this(number, patientId, branchId, reason)
    {
        if (dentistId == Guid.Empty)
        {
            throw new ArgumentException("The appointment needs a dentist.", nameof(dentistId));
        }

        Status = AppointmentStatus.Scheduled;
        SetSlot(dentistId, chairId, startsAt, endsAt);
    }

    private Appointment(int number, Guid patientId, Guid branchId, string? reason)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        Number = number;
        PatientId = patientId;
        BranchId = branchId;
        Reason = CleanReason(reason);
    }

    /// <summary>Sequential per clinic, shown as CT-0001.</summary>
    public int Number { get; private set; }

    public Guid PatientId { get; private set; }

    public Guid BranchId { get; private set; }

    /// <summary>User id of the dentist. Null only for a walk-in still waiting for one.</summary>
    public Guid? DentistId { get; private set; }

    public Guid? ChairId { get; private set; }

    public DateTime StartsAt { get; private set; }

    public DateTime EndsAt { get; private set; }

    /// <summary>Motivo de la consulta, as told at the front desk.</summary>
    public string? Reason { get; private set; }

    public AppointmentStatus Status { get; private set; }

    /// <summary>Arrived without a prior appointment: created at check-in.</summary>
    public bool IsWalkIn { get; private set; }

    /// <summary>Arrival: the waiting-room timer starts here.</summary>
    public DateTime? CheckedInAt { get; private set; }

    /// <summary>The dentist took the patient: the waiting-room timer stops, the chair timer starts.</summary>
    public DateTime? TreatmentStartedAt { get; private set; }

    public DateTime? CancelledAt { get; private set; }

    public string? CancellationReason { get; private set; }

    public string? NoShowReason { get; private set; }

    public TimeRange Range => new(StartsAt, EndsAt);

    public static string FormatNumber(int number) => $"CT-{number:0000}";

    /// <summary>
    /// A patient who arrived without an appointment: created straight in the waiting room, dentist and
    /// chair optional until treatment starts.
    /// </summary>
    public static (Appointment Appointment, AppointmentStatusHistory History) WalkIn(
        int number,
        Guid patientId,
        Guid branchId,
        Guid? dentistId,
        Guid? chairId,
        DateTime startsAt,
        DateTime endsAt,
        string? reason,
        DateTime utcNow)
    {
        EnsureUtc(utcNow);
        var appointment = new Appointment(number, patientId, branchId, reason)
        {
            Status = AppointmentStatus.InWaitingRoom,
            IsWalkIn = true,
            CheckedInAt = utcNow,
        };
        appointment.SetSlot(dentistId is { } id && id != Guid.Empty ? id : null, chairId, startsAt, endsAt);
        return (appointment, new AppointmentStatusHistory(appointment.Id, null, AppointmentStatus.InWaitingRoom, utcNow, null));
    }

    /// <summary>The history row of the booking itself.</summary>
    public AppointmentStatusHistory Booked(DateTime utcNow)
        => new(Id, null, Status, utcNow, null);

    /// <summary>Changes time, dentist or chair. Only appointments that have not started can move.</summary>
    public void Move(Guid dentistId, Guid? chairId, DateTime startsAt, DateTime endsAt)
    {
        if (!Status.IsPending())
        {
            throw new InvalidOperationException($"A {Status} appointment cannot be moved.");
        }

        if (dentistId == Guid.Empty)
        {
            throw new ArgumentException("The appointment needs a dentist.", nameof(dentistId));
        }

        SetSlot(dentistId, chairId, startsAt, endsAt);
    }

    /// <summary>Sets the dentist and chair without moving the time, until treatment starts (walk-ins get them here).</summary>
    public void Assign(Guid? dentistId, Guid? chairId)
    {
        if (!Status.CanBeAssigned())
        {
            throw new InvalidOperationException($"A {Status} appointment cannot change dentist or chair.");
        }

        DentistId = dentistId is { } id && id != Guid.Empty ? id : null;
        ChairId = chairId;
    }

    public void UpdateReason(string? reason) => Reason = CleanReason(reason);

    /// <summary>The patient confirmed (reply to the reminder, or by phone).</summary>
    public AppointmentStatusHistory Confirm(DateTime utcNow) => ChangeTo(AppointmentStatus.Confirmed, utcNow);

    /// <summary>The patient arrived: starts the waiting-room timer.</summary>
    public AppointmentStatusHistory CheckIn(DateTime utcNow)
    {
        var history = ChangeTo(AppointmentStatus.InWaitingRoom, utcNow);
        CheckedInAt = utcNow;
        return history;
    }

    /// <summary>The dentist takes the patient. Needs a dentist and a chair.</summary>
    public AppointmentStatusHistory StartTreatment(DateTime utcNow)
    {
        if (DentistId is null || ChairId is null)
        {
            throw new InvalidOperationException("Treatment needs a dentist and a chair.");
        }

        var history = ChangeTo(AppointmentStatus.InTreatment, utcNow);
        TreatmentStartedAt = utcNow;
        return history;
    }

    /// <summary>The clinical note was closed: the visit waits for payment.</summary>
    public AppointmentStatusHistory SendToBilling(ClinicalNote note, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(note);
        if (note.AppointmentId != Id || !note.IsClosed)
        {
            throw new InvalidOperationException("Only a closed clinical note of this appointment sends it to billing.");
        }

        return ChangeTo(AppointmentStatus.PendingPayment, utcNow, null);
    }

    /// <summary>A payment, partial payment or charge to account was recorded.</summary>
    public AppointmentStatusHistory Complete(DateTime utcNow) => ChangeTo(AppointmentStatus.Completed, utcNow);

    /// <summary>Cancels with a reason; frees the slot. Only appointments that have not started.</summary>
    public AppointmentStatusHistory Cancel(string reason, DateTime utcNow)
    {
        var trimmed = RequiredReason(reason);
        var history = ChangeTo(AppointmentStatus.Cancelled, utcNow, trimmed);
        CancelledAt = utcNow;
        CancellationReason = trimmed;
        return history;
    }

    /// <summary>The patient did not come. Only once the appointment's time has started; frees the slot.</summary>
    public AppointmentStatusHistory MarkNoShow(string reason, DateTime utcNow)
    {
        var trimmed = RequiredReason(reason);
        EnsureUtc(utcNow);
        if (utcNow < StartsAt)
        {
            throw new InvalidOperationException("An appointment that has not started cannot be a no-show.");
        }

        var history = ChangeTo(AppointmentStatus.NoShow, utcNow, trimmed);
        NoShowReason = trimmed;
        return history;
    }

    private AppointmentStatusHistory ChangeTo(AppointmentStatus to, DateTime utcNow, string? comment = null)
    {
        EnsureUtc(utcNow);
        AppointmentStateMachine.EnsureCanChange(Status, to);
        var history = new AppointmentStatusHistory(Id, Status, to, utcNow, comment);
        Status = to;
        return history;
    }

    private void SetSlot(Guid? dentistId, Guid? chairId, DateTime startsAt, DateTime endsAt)
    {
        var range = new TimeRange(startsAt, endsAt);
        if (range.Duration > MaxDuration)
        {
            throw new ArgumentOutOfRangeException(nameof(endsAt), "An appointment lasts at most 8 hours.");
        }

        if (!OnGrid(startsAt) || !OnGrid(endsAt))
        {
            throw new ArgumentException($"Times must fall on a {MinuteStep}-minute grid.", nameof(startsAt));
        }

        DentistId = dentistId;
        ChairId = chairId;
        StartsAt = startsAt;
        EndsAt = endsAt;
    }

    private static string RequiredReason(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        var trimmed = reason.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(trimmed.Length, CancellationReasonMaxLength, nameof(reason));
        return trimmed;
    }

    private static void EnsureUtc(DateTime utcNow)
    {
        if (utcNow.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be in UTC.", nameof(utcNow));
        }
    }

    private static bool OnGrid(DateTime time) => time.Ticks % TimeSpan.FromMinutes(MinuteStep).Ticks == 0;

    private static string? CleanReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return null;
        }

        var trimmed = reason.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(trimmed.Length, ReasonMaxLength, nameof(reason));
        return trimmed;
    }
}
