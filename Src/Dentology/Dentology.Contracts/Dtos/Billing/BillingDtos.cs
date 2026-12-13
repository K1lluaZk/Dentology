using System.ComponentModel.DataAnnotations;
using Dentology.Contracts.Dtos.Scheduling;

namespace Dentology.Contracts.Dtos.Billing;

/// <summary>Payment methods as the API names them.</summary>
public static class PaymentMethods
{
    public const string Cash = "Cash";
    public const string Card = "Card";
    public const string Transfer = "Transfer";

    public static readonly IReadOnlyList<string> All = [Cash, Card, Transfer];

    /// <summary>Card and transfer payments carry an approval number or reference.</summary>
    public static bool NeedsReference(string method) => method is Card or Transfer;
}

/// <summary>One procedure billed to the patient. <c>ChargedAt</c> is the branch's local time.</summary>
public sealed record ChargeDto(
    Guid Id,
    Guid AppointmentId,
    string AppointmentNumber,
    string Code,
    string Name,
    int? Tooth,
    string? Surfaces,
    int Quantity,
    decimal Amount,
    decimal PaidAmount,
    decimal Balance,
    DateTime ChargedAt)
{
    /// <summary>The valid invoice that covers it, if any.</summary>
    public Guid? InvoiceId { get; init; }

    public string? InvoiceNcf { get; init; }
}

public sealed record PaymentAllocationDto(Guid ChargeId, string Code, string Name, int? Tooth, string? Surfaces, decimal Amount);

/// <summary>A recorded payment; <c>Number</c> is the receipt number ("RC-000001"), times are local.</summary>
public sealed record PaymentDto(
    Guid Id,
    string Number,
    Guid PatientId,
    string PatientName,
    string PatientRecordNumber,
    decimal Amount,
    string Method,
    string? Reference,
    string? Note,
    DateTime PaidAt,
    string? ReceivedBy,
    Guid CashSessionId,
    decimal BalanceAfter,
    IReadOnlyList<PaymentAllocationDto> Allocations)
{
    /// <summary>Recorded or Voided.</summary>
    public string Status { get; init; } = "Recorded";

    public DateTime? VoidedAt { get; init; }

    public string? VoidedBy { get; init; }

    public string? VoidReason { get; init; }

    /// <summary>The invoice issued with the payment, if any.</summary>
    public Guid? InvoiceId { get; init; }

    public string? InvoiceNcf { get; init; }
}

/// <summary>Everything the patient was charged and paid; <c>Balance</c> is what they still owe.</summary>
public sealed record PatientAccountDto(
    Guid PatientId,
    string PatientName,
    string RecordNumber,
    decimal Balance,
    IReadOnlyList<ChargeDto> Charges,
    IReadOnlyList<PaymentDto> Payments)
{
    /// <summary>The patient's invoices, newest first.</summary>
    public IReadOnlyList<InvoiceDto> Invoices { get; init; } = [];
}

/// <summary>A patient with something to pay (the billing queue). <c>OldestChargeAt</c> is local.</summary>
public sealed record PendingAccountDto(
    Guid PatientId,
    string PatientName,
    string RecordNumber,
    string? Phone,
    decimal Balance,
    int ChargeCount,
    DateTime OldestChargeAt);

public sealed record MethodTotalDto(string Method, int Count, decimal Amount);

/// <summary>
/// A cashier's shift. Money fields after closing are what was counted and expected at that moment; counts and
/// totals leave voided payments out.
/// </summary>
public sealed record CashSessionDto(
    Guid Id,
    Guid BranchId,
    string BranchName,
    string Status,
    DateTime OpenedAt,
    string? OpenedBy,
    decimal OpeningFloat,
    int PaymentCount,
    decimal Total,
    IReadOnlyList<MethodTotalDto> ByMethod,
    decimal CashPayments,
    decimal ExpectedCash,
    DateTime? ClosedAt,
    string? ClosedBy,
    decimal? CountedCash,
    decimal? Difference,
    string? Notes)
{
    /// <summary>The cashier who opened it (the shift is theirs).</summary>
    public Guid OpenedById { get; init; }

    public int VoidedCount { get; init; }

    public decimal VoidedTotal { get; init; }

    /// <summary>Valid invoices issued in the shift.</summary>
    public int InvoiceCount { get; init; }

    public decimal InvoiceTotal { get; init; }

    /// <summary>Whether the current user may close it: its cashier or an admin.</summary>
    public bool CanClose { get; init; }
}

/// <summary>
/// The cash register of a branch for the current user: their open shift (if any) and their last closed one.
/// <c>OtherOpen</c> lists the other cashiers' open shifts at the branch. <c>Now</c> is local.
/// </summary>
public sealed record CashRegisterDto(
    Guid BranchId,
    IReadOnlyList<BranchOptionDto> Branches,
    DateTime Now,
    CashSessionDto? Session,
    CashSessionDto? LastClosed)
{
    public IReadOnlyList<CashSessionDto> OtherOpen { get; init; } = [];
}

public sealed class OpenCashSessionRequest
{
    public Guid BranchId { get; set; }

    [Range(typeof(decimal), "0", "10000000")]
    public decimal OpeningFloat { get; set; }
}

public sealed class CloseCashSessionRequest
{
    [Range(typeof(decimal), "0", "10000000")]
    public decimal CountedCash { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }
}

public sealed class RecordPaymentRequest
{
    public Guid PatientId { get; set; }

    /// <summary>The branch where the current user's open shift receives the money.</summary>
    public Guid BranchId { get; set; }

    [MinLength(1)]
    [MaxLength(100)]
    public List<Guid> ChargeIds { get; set; } = [];

    [Range(typeof(decimal), "0.01", "10000000")]
    public decimal Amount { get; set; }

    [Required]
    [MaxLength(16)]
    public string Method { get; set; } = PaymentMethods.Cash;

    [MaxLength(50)]
    public string? Reference { get; set; }

    [MaxLength(300)]
    public string? Note { get; set; }

    /// <summary>Also issue a fiscal invoice (NCF) for the chosen charges, in the same transaction.</summary>
    public InvoiceOptions? Invoice { get; set; }
}

public static class BillingErrorCodes
{
    public const string NoOpenCashSession = "no_open_cash_session";
    public const string CashSessionAlreadyOpen = "cash_session_already_open";
    public const string CashSessionClosed = "cash_session_closed";
    public const string InvalidCharges = "invalid_charges";
    public const string AmountExceedsBalance = "amount_exceeds_balance";
    public const string InvalidAmount = "invalid_amount";
    public const string InvalidPaymentMethod = "invalid_payment_method";
    public const string ReferenceRequired = "reference_required";
    public const string ClosingNoteRequired = "closing_note_required";
}
