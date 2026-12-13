using Dentology.Domain.Core;

namespace Dentology.Domain.Billing;

public enum PaymentStatus
{
    Recorded,
    Voided,
}

/// <summary>
/// Money received from a patient in an open cash session. It covers the chosen charges oldest first: each one in
/// full until the money runs out, so the last one may stay partly paid (partial payment). The patient's balance
/// after the payment is kept for the receipt. Payments are never edited or deleted; an admin may void one, with a
/// reason, while its cash shift is open: the charges get their balance back and the shift stops counting it.
/// </summary>
public sealed class Payment : BaseEntity, IAuditedEntity
{
    public const int MaxReferenceLength = 50;
    public const int MaxNoteLength = 300;
    public const int MaxVoidReasonLength = 300;

    private readonly List<PaymentAllocation> _allocations = [];

    private Payment()
    {
    }

    public Guid PatientId { get; private set; }

    public Guid CashSessionId { get; private set; }

    public Guid BranchId { get; private set; }

    /// <summary>Receipt number, sequential per clinic.</summary>
    public int Number { get; private set; }

    public decimal Amount { get; private set; }

    public PaymentMethod Method { get; private set; }

    /// <summary>Approval number (card) or transfer reference; null for cash.</summary>
    public string? Reference { get; private set; }

    public string? Note { get; private set; }

    public DateTime PaidAt { get; private set; }

    /// <summary>What the patient still owed, over all charges, right after this payment.</summary>
    public decimal BalanceAfter { get; private set; }

    public IReadOnlyList<PaymentAllocation> Allocations => _allocations;

    public PaymentStatus Status { get; private set; }

    public DateTime? VoidedAt { get; private set; }

    public Guid? VoidedBy { get; private set; }

    public string? VoidReason { get; private set; }

    public bool IsVoided => Status == PaymentStatus.Voided;

    public static string FormatNumber(int number) => $"RC-{number:000000}";

    /// <param name="session">The branch's open cash session.</param>
    /// <param name="number">The next receipt number.</param>
    /// <param name="unpaid">Every unpaid charge of the patient, oldest first.</param>
    /// <param name="chosen">The charges this payment covers; a subset of <paramref name="unpaid"/>.</param>
    public static Payment Record(
        CashSession session,
        int number,
        IReadOnlyList<Charge> unpaid,
        IReadOnlyCollection<Guid> chosen,
        decimal amount,
        PaymentMethod method,
        string? reference,
        string? note,
        DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(unpaid);
        ArgumentNullException.ThrowIfNull(chosen);
        if (!session.IsOpen)
        {
            throw new InvalidOperationException("Payments go into an open cash session.");
        }

        if (utcNow.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be in UTC.", nameof(utcNow));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        var patientId = unpaid.Count == 0 ? Guid.Empty : unpaid[0].PatientId;
        if (unpaid.Any(c => c.PatientId != patientId || c.ClinicId != session.ClinicId || c.IsPaid))
        {
            throw new ArgumentException("Unpaid charges of one patient of the session's clinic.", nameof(unpaid));
        }

        var charges = unpaid.Where(c => chosen.Contains(c.Id)).ToList();
        if (charges.Count == 0 || charges.Count != chosen.Distinct().Count())
        {
            throw new ArgumentException("Pick one or more of the patient's unpaid charges.", nameof(chosen));
        }

        if (!Money.IsPositive(amount) || amount > charges.Sum(c => c.Balance))
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "A payment is more than zero and at most the chosen charges' balance.");
        }

        var cleanReference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        if (method == PaymentMethod.Cash ? cleanReference is not null : cleanReference is null || cleanReference.Length > MaxReferenceLength)
        {
            throw new ArgumentException("Card and transfer payments need a reference; cash payments have none.", nameof(reference));
        }

        var cleanNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (cleanNote?.Length > MaxNoteLength)
        {
            throw new ArgumentException($"A note has at most {MaxNoteLength} characters.", nameof(note));
        }

        var payment = new Payment
        {
            ClinicId = session.ClinicId,
            PatientId = patientId,
            CashSessionId = session.Id,
            BranchId = session.BranchId,
            Number = number,
            Amount = amount,
            Method = method,
            Reference = cleanReference,
            Note = cleanNote,
            PaidAt = utcNow,
        };

        var left = amount;
        foreach (var charge in charges)
        {
            if (left == 0)
            {
                break;
            }

            var part = Math.Min(left, charge.Balance);
            charge.Pay(part);
            payment._allocations.Add(new PaymentAllocation(charge.Id, part));
            left -= part;
        }

        payment.BalanceAfter = unpaid.Sum(c => c.Balance);
        return payment;
    }

    /// <summary>
    /// Voids the payment while its shift is open: each charge it covered gets that money back as balance.
    /// The receipt number stays used; appointments it completed stay completed.
    /// </summary>
    /// <param name="charges">The charges the payment covered.</param>
    public void Void(string reason, CashSession session, IReadOnlyCollection<Charge> charges, Guid voidedBy, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(charges);
        if (IsVoided)
        {
            throw new InvalidOperationException("The payment is already voided.");
        }

        if (session.Id != CashSessionId || !session.IsOpen)
        {
            throw new InvalidOperationException("A payment is voided while its cash shift is open.");
        }

        VoidRules.Check(reason, utcNow, MaxVoidReasonLength);
        var byId = charges.ToDictionary(c => c.Id);
        if (_allocations.Any(a => !byId.ContainsKey(a.ChargeId)))
        {
            throw new ArgumentException("Pass every charge the payment covered.", nameof(charges));
        }

        foreach (var allocation in _allocations)
        {
            byId[allocation.ChargeId].Unpay(allocation.Amount);
        }

        Status = PaymentStatus.Voided;
        VoidedAt = utcNow;
        VoidedBy = voidedBy;
        VoidReason = reason.Trim();
    }
}
