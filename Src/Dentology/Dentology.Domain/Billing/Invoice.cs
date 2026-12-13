using Dentology.Domain.Clinical;
using Dentology.Domain.Core;

namespace Dentology.Domain.Billing;

public enum InvoiceStatus
{
    Issued,
    Voided,
}

/// <summary>One charge on the invoice, copied when it was issued.</summary>
public sealed class InvoiceLine
{
    private InvoiceLine()
    {
    }

    internal InvoiceLine(Charge charge)
    {
        ChargeId = charge.Id;
        Code = charge.Code;
        Name = charge.Name;
        Tooth = charge.Tooth;
        Surfaces = charge.Surfaces;
        Quantity = charge.Quantity;
        UnitPrice = charge.UnitPrice;
        Amount = charge.Amount;
    }

    public Guid ChargeId { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public int? Tooth { get; private set; }

    public ToothSurfaces Surfaces { get; private set; }

    public int Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public decimal Amount { get; private set; }
}

/// <summary>
/// A fiscal invoice (factura con NCF) for charges of one patient. It takes the next number of a usable range of its
/// type. A charge is on at most one valid invoice. Voiding keeps the NCF (it is reported as voided, never reused)
/// and frees the charges for a new invoice. Invoices are never edited or deleted.
/// </summary>
public sealed class Invoice : BaseEntity, IAuditedEntity
{
    public const int NcfLength = 11;
    public const int CustomerNameMaxLength = 150;
    public const int VoidReasonMaxLength = 300;

    private readonly List<InvoiceLine> _lines = [];

    private Invoice()
    {
    }

    public Guid PatientId { get; private set; }

    public Guid BranchId { get; private set; }

    public FiscalReceiptType Type { get; private set; }

    /// <summary>"B0200000001".</summary>
    public string Ncf { get; private set; } = string.Empty;

    public Guid FiscalSequenceId { get; private set; }

    /// <summary>The range's expiry, printed on the invoice.</summary>
    public DateOnly NcfExpiresOn { get; private set; }

    public DateTime IssuedAt { get; private set; }

    public Guid IssuedBy { get; private set; }

    /// <summary>The cashier's shift it was issued in, when issued with a payment or from the cash register.</summary>
    public Guid? CashSessionId { get; private set; }

    /// <summary>The payment it was issued with, if any.</summary>
    public Guid? PaymentId { get; private set; }

    public string CustomerName { get; private set; } = string.Empty;

    /// <summary>RNC (9 digits) or cédula (11 digits); required except on Consumo invoices.</summary>
    public string? CustomerTaxId { get; private set; }

    public IReadOnlyList<InvoiceLine> Lines => _lines;

    public decimal Total { get; private set; }

    public InvoiceStatus Status { get; private set; }

    public DateTime? VoidedAt { get; private set; }

    public Guid? VoidedBy { get; private set; }

    public string? VoidReason { get; private set; }

    public bool IsVoided => Status == InvoiceStatus.Voided;

    /// <summary>9 digits (RNC) or 11 digits (cédula), without dashes.</summary>
    public static bool IsValidTaxId(string? taxId) => taxId is { Length: 9 or 11 } && taxId.All(char.IsAsciiDigit);

    /// <summary>Digits only: "001-1234567-8" → "00112345678".</summary>
    public static string? CleanTaxId(string? taxId)
        => string.IsNullOrWhiteSpace(taxId) ? null : new string([.. taxId.Where(c => !char.IsWhiteSpace(c) && c != '-')]);

    /// <param name="sequence">A usable range of <paramref name="type"/>; its next number becomes the NCF.</param>
    /// <param name="charges">Charges of one patient that are on no valid invoice.</param>
    public static Invoice Issue(
        FiscalSequence sequence,
        IReadOnlyList<Charge> charges,
        string customerName,
        string? customerTaxId,
        Guid branchId,
        Guid issuedBy,
        Guid? cashSessionId,
        DateTime utcNow,
        DateOnly localToday,
        Guid? paymentId = null)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        ArgumentNullException.ThrowIfNull(charges);
        if (utcNow.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be in UTC.", nameof(utcNow));
        }

        if (charges.Count == 0 || charges.Select(c => c.PatientId).Distinct().Count() != 1 || charges.Any(c => c.InvoiceId is not null))
        {
            throw new ArgumentException("An invoice covers uninvoiced charges of one patient.", nameof(charges));
        }

        if (charges.Select(c => c.Id).Distinct().Count() != charges.Count)
        {
            throw new ArgumentException("A charge is invoiced once.", nameof(charges));
        }

        var name = customerName?.Trim() ?? string.Empty;
        if (name.Length is 0 or > CustomerNameMaxLength)
        {
            throw new ArgumentException("The invoice names its customer.", nameof(customerName));
        }

        var taxId = CleanTaxId(customerTaxId);
        if ((taxId is not null && !IsValidTaxId(taxId)) || (sequence.Type.NeedsCustomerTaxId() && taxId is null))
        {
            throw new ArgumentException("A valid RNC or cédula is needed for this receipt type.", nameof(customerTaxId));
        }

        var invoice = new Invoice
        {
            ClinicId = sequence.ClinicId,
            PatientId = charges[0].PatientId,
            BranchId = branchId,
            Type = sequence.Type,
            FiscalSequenceId = sequence.Id,
            NcfExpiresOn = sequence.ExpiresOn,
            IssuedAt = utcNow,
            IssuedBy = issuedBy,
            CashSessionId = cashSessionId,
            PaymentId = paymentId,
            CustomerName = name,
            CustomerTaxId = taxId,
            Total = charges.Sum(c => c.Amount),
            Status = InvoiceStatus.Issued,
        };
        invoice.Ncf = sequence.Take(localToday);
        foreach (var charge in charges)
        {
            invoice._lines.Add(new InvoiceLine(charge));
            charge.MarkInvoiced(invoice.Id);
        }

        return invoice;
    }

    /// <summary>Voids the invoice; its NCF stays used and its charges can be invoiced again.</summary>
    /// <param name="charges">The invoice's charges.</param>
    public void Void(string reason, IReadOnlyCollection<Charge> charges, Guid voidedBy, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(charges);
        if (IsVoided)
        {
            throw new InvalidOperationException("The invoice is already voided.");
        }

        VoidRules.Check(reason, utcNow, VoidReasonMaxLength);
        if (charges.Count != _lines.Count || charges.Any(c => c.InvoiceId != Id))
        {
            throw new ArgumentException("Pass exactly the invoice's charges.", nameof(charges));
        }

        foreach (var charge in charges)
        {
            charge.MarkInvoiced(null);
        }

        Status = InvoiceStatus.Voided;
        VoidedAt = utcNow;
        VoidedBy = voidedBy;
        VoidReason = reason.Trim();
    }
}

internal static class VoidRules
{
    public static void Check(string? reason, DateTime utcNow, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > maxLength)
        {
            throw new ArgumentException($"A void needs a reason of at most {maxLength} characters.", nameof(reason));
        }

        if (utcNow.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be in UTC.", nameof(utcNow));
        }
    }
}
