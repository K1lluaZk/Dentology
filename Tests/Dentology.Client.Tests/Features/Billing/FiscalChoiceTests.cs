using Dentology.Client.Features.Billing;
using Dentology.Contracts.Dtos.Billing;

namespace Dentology.Client.Tests.Features.Billing;

public class FiscalChoiceTests
{
    [Theory]
    [InlineData(FiscalReceiptTypeNames.Consumo, null, null)]
    [InlineData(FiscalReceiptTypeNames.Consumo, "001-1234567-8", null)]
    [InlineData(FiscalReceiptTypeNames.CreditoFiscal, null, "BillingError_customer_tax_id_required")]
    [InlineData(FiscalReceiptTypeNames.CreditoFiscal, "131 12345 6", null)]
    [InlineData(FiscalReceiptTypeNames.Gubernamental, "13112345A", "BillingError_invalid_customer_tax_id")]
    [InlineData(FiscalReceiptTypeNames.Consumo, "1234567890", "BillingError_invalid_customer_tax_id")]
    public void TaxId_IsCheckedAsTheApiChecksIt(string type, string? taxId, string? errorKey)
        => Assert.Equal(errorKey, new FiscalChoice { Type = type, CustomerTaxId = taxId }.TaxIdErrorKey);

    [Fact]
    public void Options_CarryDigitsOnly_AndNoBlankName()
    {
        var options = new FiscalChoice { Type = FiscalReceiptTypeNames.CreditoFiscal, CustomerName = "  ", CustomerTaxId = "131-12345-6" }.ToOptions();

        Assert.Equal((FiscalReceiptTypeNames.CreditoFiscal, (string?)null, "131123456"), (options.Type, options.CustomerName, options.CustomerTaxId));
    }

    [Fact]
    public void AnUnavailableType_FallsBackToTheFirstAvailable()
    {
        var choice = new FiscalChoice();

        choice.FitTo([new(FiscalReceiptTypeNames.Consumo, "B02", false, false), new(FiscalReceiptTypeNames.CreditoFiscal, "B01", true, true)]);

        Assert.Equal(FiscalReceiptTypeNames.CreditoFiscal, choice.Type);
    }

    [Fact]
    public void Prefixes_FollowDgii()
        => Assert.Equal(["B02", "B01", "B14", "B15"], FiscalReceiptTypeNames.All.Select(FiscalReceiptTypeNames.Prefix));
}
