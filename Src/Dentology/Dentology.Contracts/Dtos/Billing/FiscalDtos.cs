using System.ComponentModel.DataAnnotations;

namespace Dentology.Contracts.Dtos.Billing;

/// <summary>Fiscal receipt (NCF) types as the API names them.</summary>
public static class FiscalReceiptTypeNames
{
    public const string CreditoFiscal = "CreditoFiscal";
    public const string Consumo = "Consumo";
    public const string RegimenEspecial = "RegimenEspecial";
    public const string Gubernamental = "Gubernamental";

    public static readonly IReadOnlyList<string> All = [Consumo, CreditoFiscal, RegimenEspecial, Gubernamental];

    /// <summary>"B01", "B02", "B14", "B15"; empty for an unknown type.</summary>
    public static string Prefix(string type) => type switch
    {
        CreditoFiscal => "B01",
        Consumo => "B02",
        RegimenEspecial => "B14",
        Gubernamental => "B15",
        _ => string.Empty,
    };

    /// <summary>Every type but Consumo names the customer's RNC or cédula.</summary>
    public static bool NeedsTaxId(string type) => type != Consumo;
}

/// <summary>
/// An authorized NCF range. <c>IsLow</c>: few numbers left (10% or 20 numbers, whichever is more);
/// <c>ExpiresSoon</c>: 30 days or less to its expiry.
/// </summary>
public sealed record FiscalSequenceDto(
    Guid Id,
    string Type,
    string Prefix,
    int From,
    int To,
    int Next,
    int Used,
    int Remaining,
    DateOnly ExpiresOn,
    bool IsActive,
    bool IsUsable,
    bool IsLow,
    bool ExpiresSoon,
    string? NextNcf);

/// <summary>Receipt types the clinic can issue right now (a usable range exists).</summary>
public sealed record ReceiptTypeOptionDto(string Type, string Prefix, bool Available, bool NeedsTaxId);

public sealed class AddFiscalSequenceRequest
{
    [Required]
    [MaxLength(24)]
    public string Type { get; set; } = FiscalReceiptTypeNames.Consumo;

    [Range(1, 99_999_999)]
    public int From { get; set; }

    [Range(1, 99_999_999)]
    public int To { get; set; }

    public DateOnly ExpiresOn { get; set; }
}

public sealed record InvoiceLineDto(Guid ChargeId, string Code, string Name, int? Tooth, string? Surfaces, int Quantity, decimal UnitPrice, decimal Amount);

/// <summary>A fiscal invoice. Times are the branch's local time; <c>Status</c> is Issued or Voided.</summary>
public sealed record InvoiceDto(
    Guid Id,
    string Ncf,
    string Type,
    Guid PatientId,
    string PatientName,
    string PatientRecordNumber,
    string CustomerName,
    string? CustomerTaxId,
    DateTime IssuedAt,
    string? IssuedBy,
    DateOnly NcfExpiresOn,
    Guid? CashSessionId,
    Guid? PaymentId,
    IReadOnlyList<InvoiceLineDto> Lines,
    decimal Total,
    string Status,
    DateTime? VoidedAt,
    string? VoidedBy,
    string? VoidReason);

/// <summary>The fiscal part of a payment, or a standalone invoice's receipt type and customer.</summary>
public sealed class InvoiceOptions
{
    [Required]
    [MaxLength(24)]
    public string Type { get; set; } = FiscalReceiptTypeNames.Consumo;

    /// <summary>Defaults to the patient's name.</summary>
    [MaxLength(150)]
    public string? CustomerName { get; set; }

    /// <summary>RNC (9 digits) or cédula (11 digits); dashes allowed.</summary>
    [MaxLength(20)]
    public string? CustomerTaxId { get; set; }
}

public sealed class IssueInvoiceRequest
{
    public Guid PatientId { get; set; }

    /// <summary>The branch that issues it (its shift, if the user has one open there, is noted).</summary>
    public Guid BranchId { get; set; }

    [MinLength(1)]
    [MaxLength(100)]
    public List<Guid> ChargeIds { get; set; } = [];

    [Required]
    public InvoiceOptions Invoice { get; set; } = new();
}

/// <summary>A blank or too long reason is refused by the service with <c>void_reason_required</c>.</summary>
public sealed class VoidRequest
{
    public string Reason { get; set; } = string.Empty;
}

public static class FiscalErrorCodes
{
    public const string InvalidReceiptType = "invalid_receipt_type";
    public const string InvalidFiscalRange = "invalid_fiscal_range";
    public const string FiscalRangeOverlap = "fiscal_range_overlap";
    public const string NoFiscalSequence = "no_fiscal_sequence";
    public const string ClinicTaxIdRequired = "clinic_tax_id_required";
    public const string CustomerTaxIdRequired = "customer_tax_id_required";
    public const string InvalidCustomerTaxId = "invalid_customer_tax_id";
    public const string ChargesAlreadyInvoiced = "charges_already_invoiced";
    public const string VoidReasonRequired = "void_reason_required";
    public const string AlreadyVoided = "already_voided";
    public const string NotYourCashSession = "not_your_cash_session";
}
