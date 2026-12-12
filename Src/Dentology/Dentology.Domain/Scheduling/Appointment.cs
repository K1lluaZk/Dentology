using Dentology.Domain.Core;

namespace Dentology.Domain.Scheduling;

/// <summary>
/// Cita. Times are UTC. The chair may stay empty until treatment starts (docs/decisions.md);
/// whether the slot is free is checked by <see cref="SchedulingRules"/> before saving.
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

    public Appointment(int number, Guid patientId, Guid branchId, Guid dentistId, Guid? chairId, DateTime startsAt, DateTime endsAt, string? reason)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        Number = number;
        PatientId = patientId;
        BranchId = branchId;
        Reason = CleanReason(reason);
        Status = AppointmentStatus.Scheduled;
        SetSlot(dentistId, chairId, startsAt, endsAt);
    }

    /// <summary>Sequential per clinic, shown as CT-0001.</summary>
    public int Number { get; private set; }

    public Guid PatientId { get; private set; }

    public Guid BranchId { get; private set; }

    /// <summary>User id of the dentist.</summary>
    public Guid DentistId { get; private set; }

    public Guid? ChairId { get; private set; }

    public DateTime StartsAt { get; private set; }

    public DateTime EndsAt { get; private set; }

    /// <summary>Motivo de la consulta, as told at the front desk.</summary>
    public string? Reason { get; private set; }

    public AppointmentStatus Status { get; private set; }

    public DateTime? CancelledAt { get; private set; }

    public string? CancellationReason { get; private set; }

    public TimeRange Range => new(StartsAt, EndsAt);

    public static string FormatNumber(int number) => $"CT-{number:0000}";

    /// <summary>Changes time, dentist or chair. Only appointments that have not started can move.</summary>
    public void Move(Guid dentistId, Guid? chairId, DateTime startsAt, DateTime endsAt)
    {
        if (!Status.IsPending())
        {
            throw new InvalidOperationException($"A {Status} appointment cannot be moved.");
        }

        SetSlot(dentistId, chairId, startsAt, endsAt);
    }

    public void UpdateReason(string? reason) => Reason = CleanReason(reason);

    /// <summary>Cancels with a reason; frees the slot. Only appointments that have not started.</summary>
    public void Cancel(string reason, DateTime utcNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        var trimmed = reason.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(trimmed.Length, CancellationReasonMaxLength, nameof(reason));
        if (utcNow.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be in UTC.", nameof(utcNow));
        }

        if (!Status.IsPending())
        {
            throw new InvalidOperationException($"A {Status} appointment cannot be cancelled.");
        }

        Status = AppointmentStatus.Cancelled;
        CancelledAt = utcNow;
        CancellationReason = trimmed;
    }

    private void SetSlot(Guid dentistId, Guid? chairId, DateTime startsAt, DateTime endsAt)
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

        if (dentistId == Guid.Empty)
        {
            throw new ArgumentException("The appointment needs a dentist.", nameof(dentistId));
        }

        DentistId = dentistId;
        ChairId = chairId;
        StartsAt = startsAt;
        EndsAt = endsAt;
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
