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
    DateTime ChargedAt);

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
    IReadOnlyList<PaymentAllocationDto> Allocations);

/// <summary>Everything the patient was charged and paid; <c>Balance</c> is what they still owe.</summary>
public sealed record PatientAccountDto(
    Guid PatientId,
    string PatientName,
    string RecordNumber,
    decimal Balance,
    IReadOnlyList<ChargeDto> Charges,
    IReadOnlyList<PaymentDto> Payments);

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

/// <summary>A cashier shift. Money fields after closing are what was counted and expected at that moment.</summary>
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
    string? Notes);

/// <summary>The cash register of a branch: its open shift (if any) and the last one closed. <c>Now</c> is local.</summary>
public sealed record CashRegisterDto(
    Guid BranchId,
    IReadOnlyList<BranchOptionDto> Branches,
    DateTime Now,
    CashSessionDto? Session,
    CashSessionDto? LastClosed);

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

    /// <summary>The branch whose open cash session receives the money.</summary>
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
