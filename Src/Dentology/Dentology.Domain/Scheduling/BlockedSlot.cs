using Dentology.Domain.Core;

namespace Dentology.Domain.Scheduling;

/// <summary>
/// Horario bloqueado: a chair (maintenance), a dentist (course, vacation) or the whole branch (holiday)
/// is unavailable. Removing one is a soft delete.
/// </summary>
public sealed class BlockedSlot : BaseEntity, IAuditedEntity
{
    public const int ReasonMaxLength = 200;

    private BlockedSlot()
    {
    }

    public BlockedSlot(Guid branchId, Guid? chairId, Guid? dentistId, DateTime startsAt, DateTime endsAt, string reason)
    {
        if (chairId is not null && dentistId is not null)
        {
            throw new ArgumentException("Block a chair or a dentist, not both.", nameof(dentistId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        var trimmed = reason.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(trimmed.Length, ReasonMaxLength, nameof(reason));
        _ = new TimeRange(startsAt, endsAt);

        BranchId = branchId;
        ChairId = chairId;
        DentistId = dentistId;
        StartsAt = startsAt;
        EndsAt = endsAt;
        Reason = trimmed;
    }

    public Guid BranchId { get; private set; }

    /// <summary>Blocked chair; null with a null <see cref="DentistId"/> = the whole branch.</summary>
    public Guid? ChairId { get; private set; }

    public Guid? DentistId { get; private set; }

    public DateTime StartsAt { get; private set; }

    public DateTime EndsAt { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    public bool IsWholeBranch => ChairId is null && DentistId is null;

    /// <summary>True when this block makes the chair or the dentist unavailable over [startsAt, endsAt).</summary>
    public bool Blocks(Guid branchId, Guid? chairId, Guid? dentistId, DateTime startsAt, DateTime endsAt)
        => BranchId == branchId
            && StartsAt < endsAt && startsAt < EndsAt
            && (IsWholeBranch || (ChairId is not null && ChairId == chairId) || (DentistId is not null && DentistId == dentistId));
}
