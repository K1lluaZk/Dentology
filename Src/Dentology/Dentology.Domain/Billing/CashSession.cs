using Dentology.Domain.Core;

namespace Dentology.Domain.Billing;

public enum CashSessionStatus
{
    Open,
    Closed,
}

/// <summary>
/// A cashier's shift at one branch: each cashier opens their own, and their payments go into it. Expected cash =
/// opening float + cash payments of the shift that were not voided; at closing the counted cash is compared with
/// it, and a difference needs a note. Once closed, the shift takes no more payments or voids.
/// </summary>
public sealed class CashSession : BaseEntity, IAuditedEntity
{
    public const int MaxNotesLength = 500;

    private CashSession()
    {
    }

    public Guid BranchId { get; private set; }

    public Guid OpenedBy { get; private set; }

    public DateTime OpenedAt { get; private set; }

    public decimal OpeningFloat { get; private set; }

    public CashSessionStatus Status { get; private set; }

    public DateTime? ClosedAt { get; private set; }

    public Guid? ClosedBy { get; private set; }

    public decimal? ExpectedCash { get; private set; }

    public decimal? CountedCash { get; private set; }

    public string? Notes { get; private set; }

    public bool IsOpen => Status == CashSessionStatus.Open;

    /// <summary>Counted minus expected; positive means more cash than expected.</summary>
    public decimal? Difference => CountedCash - ExpectedCash;

    public static CashSession Open(Guid branchId, Guid openedBy, decimal openingFloat, DateTime utcNow)
    {
        if (!Money.IsValid(openingFloat))
        {
            throw new ArgumentOutOfRangeException(nameof(openingFloat), "The opening float is between 0 and the maximum, with two decimals.");
        }

        if (utcNow.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be in UTC.", nameof(utcNow));
        }

        return new CashSession
        {
            BranchId = branchId,
            OpenedBy = openedBy,
            OpenedAt = utcNow,
            OpeningFloat = openingFloat,
            Status = CashSessionStatus.Open,
        };
    }

    /// <summary>Opening float plus the cash payments of this shift, voided ones left out.</summary>
    public decimal ExpectedCashFrom(IEnumerable<Payment> payments)
    {
        ArgumentNullException.ThrowIfNull(payments);
        return OpeningFloat + payments.Where(p => p.CashSessionId == Id && p.Method == PaymentMethod.Cash && !p.IsVoided).Sum(p => p.Amount);
    }

    public void Close(IReadOnlyCollection<Payment> payments, decimal countedCash, string? notes, Guid closedBy, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(payments);
        if (!IsOpen)
        {
            throw new InvalidOperationException("The cash session is already closed.");
        }

        if (!Money.IsValid(countedCash))
        {
            throw new ArgumentOutOfRangeException(nameof(countedCash), "Counted cash is between 0 and the maximum, with two decimals.");
        }

        if (utcNow.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be in UTC.", nameof(utcNow));
        }

        if (payments.Any(p => p.CashSessionId != Id))
        {
            throw new ArgumentException("Only this session's payments count.", nameof(payments));
        }

        var expected = ExpectedCashFrom(payments);
        var cleanNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (countedCash != expected && cleanNotes is null)
        {
            throw new ArgumentException("A difference between counted and expected cash needs a note.", nameof(notes));
        }

        if (cleanNotes?.Length > MaxNotesLength)
        {
            throw new ArgumentException($"Notes have at most {MaxNotesLength} characters.", nameof(notes));
        }

        Status = CashSessionStatus.Closed;
        ClosedAt = utcNow;
        ClosedBy = closedBy;
        ExpectedCash = expected;
        CountedCash = countedCash;
        Notes = cleanNotes;
    }
}
