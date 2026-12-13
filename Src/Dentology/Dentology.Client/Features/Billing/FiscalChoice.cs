using Dentology.Contracts.Dtos.Billing;

namespace Dentology.Client.Features.Billing;

/// <summary>The receipt type and customer typed for an invoice; checked here as the API checks it.</summary>
public sealed class FiscalChoice
{
    public string Type { get; set; } = FiscalReceiptTypeNames.Consumo;

    public string? CustomerName { get; set; }

    public string? CustomerTaxId { get; set; }

    public bool NeedsTaxId => FiscalReceiptTypeNames.NeedsTaxId(Type);

    /// <summary>Digits only, or null when blank.</summary>
    public string? CleanTaxId => string.IsNullOrWhiteSpace(CustomerTaxId)
        ? null
        : new string([.. CustomerTaxId.Where(c => !char.IsWhiteSpace(c) && c != '-')]);

    /// <summary>The resource key of the tax id's problem, or null when it is fine.</summary>
    public string? TaxIdErrorKey => CleanTaxId switch
    {
        null when NeedsTaxId => "BillingError_customer_tax_id_required",
        { } taxId when taxId.Length is not (9 or 11) || !taxId.All(char.IsAsciiDigit) => "BillingError_invalid_customer_tax_id",
        _ => null,
    };

    public InvoiceOptions ToOptions() => new()
    {
        Type = Type,
        CustomerName = string.IsNullOrWhiteSpace(CustomerName) ? null : CustomerName.Trim(),
        CustomerTaxId = CleanTaxId,
    };

    /// <summary>Picks the first available type when the current one cannot be issued.</summary>
    public void FitTo(IReadOnlyList<ReceiptTypeOptionDto> types)
    {
        ArgumentNullException.ThrowIfNull(types);
        if (!types.Any(t => t.Available && t.Type == Type) && types.FirstOrDefault(t => t.Available) is { } first)
        {
            Type = first.Type;
        }
    }
}
