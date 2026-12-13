using Bunit;
using Bunit.TestDoubles;
using Dentology.Client.Features.Billing;
using Dentology.Client.Shared;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Billing;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Billing;

/// <summary>Sprints 14–15 on the payment page: invoices with NCF, invoicing paid charges and voiding invoices.</summary>
public class InvoicingTests : SpanishTestContext
{
    private readonly FakeBillingApi _api = new();
    private readonly BunitAuthorizationContext _auth;

    public InvoicingTests()
    {
        Services.AddSingleton<IBillingApi>(_api);
        JSInterop.SetupVoid(BrowserFiles.SaveFunction, _ => true).SetVoidResult();
        _auth = AddAuthorization();
        _auth.SetAuthorized("Laura Peña").SetRoles(Roles.Receptionist);
    }

    private IRenderedComponent<RecordPaymentPage> RenderPage()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"caja/cobrar/{FakeBillingApi.PatientId}");
        return Render<RecordPaymentPage>(p => p.Add(x => x.PatientId, FakeBillingApi.PatientId));
    }

    private static void Submit(IRenderedComponent<RecordPaymentPage> cut)
        => cut.InvokeAsync(() => cut.FindAll("button.btn-primary").Single(b => b.TextContent.Trim() == "Registrar pago").Click());

    private static void PickType(IRenderedComponent<RecordPaymentPage> cut, string prefix)
        => cut.InvokeAsync(() => cut.FindAll(".receipt-types button").Single(b => b.TextContent.Contains(prefix, StringComparison.Ordinal)).Click());

    [Fact]
    public void OnlyTypesWithAUsableRange_AreOffered()
    {
        var cut = RenderPage();

        cut.InvokeAsync(() => cut.Find(".with-invoice").Change(true));

        Assert.Equal(["Consumidor final B02", "Crédito fiscal B01"], cut.FindAll(".receipt-types button").Select(b => string.Join(' ', b.TextContent.Split((char[])['\n', ' '], StringSplitOptions.RemoveEmptyEntries))));
        Assert.Equal("true", cut.FindAll(".receipt-types button")[0].GetAttribute("aria-pressed"));
    }

    [Fact]
    public void APaymentWithAnInvoice_SendsTheTypeAndCustomer_AndDownloadsBoth()
    {
        var cut = RenderPage();
        cut.InvokeAsync(() => cut.Find(".with-invoice").Change(true));
        PickType(cut, "B01");
        cut.InvokeAsync(() => cut.Find(".tax-id").Change("131-12345-6"));

        Submit(cut);

        var options = Assert.Single(_api.Recorded).Invoice!;
        Assert.Equal((FiscalReceiptTypeNames.CreditoFiscal, "131123456", (string?)null), (options.Type, options.CustomerTaxId, options.CustomerName));
        cut.WaitForAssertion(() => Assert.Contains("Factura emitida con NCF B0200000001", cut.Find(".payment-done").TextContent, StringComparison.Ordinal));
        Assert.Single(_api.ReceiptRequests);
        Assert.Single(_api.InvoicePdfRequests);
        Assert.Contains("B0200000001", cut.Find(".invoices-table .ncf").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void CreditoFiscal_WithoutTheCustomersRnc_IsStoppedHere()
    {
        var cut = RenderPage();
        cut.InvokeAsync(() => cut.Find(".with-invoice").Change(true));
        PickType(cut, "B01");

        Submit(cut);

        Assert.Empty(_api.Recorded);
        Assert.Contains("necesita el RNC o la cédula", cut.Find(".fiscal-fields .form-error").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void AWrongRnc_IsStoppedHere_EvenOnConsumo()
    {
        var cut = RenderPage();
        cut.InvokeAsync(() => cut.Find(".with-invoice").Change(true));
        cut.InvokeAsync(() => cut.Find(".tax-id").Change("1234"));

        Submit(cut);

        Assert.Empty(_api.Recorded);
        Assert.Contains("9 dígitos", cut.Find(".fiscal-fields .form-error").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutUsableRanges_TheInvoiceOptionIsOff_AndSaysWhy()
    {
        for (var i = 0; i < _api.ReceiptTypes.Count; i++)
        {
            _api.ReceiptTypes[i] = _api.ReceiptTypes[i] with { Available = false };
        }

        var cut = RenderPage();

        Assert.True(cut.Find(".with-invoice").HasAttribute("disabled"));
        Assert.Contains("No hay secuencias NCF vigentes", cut.Find(".fiscal-blocker").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void AChargeWithAnInvoice_GetsNoSecondOne()
    {
        _api.Account = _api.Account with { Charges = [FakeBillingApi.Resin with { InvoiceId = Guid.NewGuid(), InvoiceNcf = "B0200000009" }, FakeBillingApi.Cleaning] };

        var cut = RenderPage();

        Assert.Contains("NCF B0200000009", cut.Find(".charges-table").TextContent, StringComparison.Ordinal);
        Assert.True(cut.Find(".with-invoice").HasAttribute("disabled"));
        Assert.Contains("ya tienen factura", cut.Find(".fiscal-blocker").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void PaidChargesWithoutAnInvoice_CanBeInvoicedLater()
    {
        var paid = FakeBillingApi.Charge(FakeBillingApi.VisitA, "EXT-01", "Extracción simple", 18, 2000m, 2000m);
        _api.Account = _api.Account with { Charges = [.. _api.Account.Charges, paid] };
        var cut = RenderPage();
        Assert.Contains("1 cargos pagados sin factura (RD$ 2,000.00)", cut.Find(".invoice-paid").TextContent, StringComparison.Ordinal);

        cut.InvokeAsync(() => cut.Find(".start-invoice-paid").Click());
        cut.InvokeAsync(() => cut.Find(".issue-paid").Click());

        var issued = Assert.Single(_api.Issued);
        Assert.Equal([paid.Id], issued.ChargeIds);
        Assert.Equal(FiscalReceiptTypeNames.Consumo, issued.Invoice.Type);
        cut.WaitForAssertion(() => Assert.Contains("B0200000001", cut.Find(".invoices-table").TextContent, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".invoice-paid"));
    }

    [Fact]
    public void TheReceptionist_CannotVoidAnInvoice()
    {
        _api.Account = _api.Account with { Invoices = [FakeBillingApi.Invoice("B0200000004", 3500m)] };

        var cut = RenderPage();

        Assert.Single(cut.FindAll(".invoices-table .invoice-pdf"));
        Assert.Empty(cut.FindAll(".void-invoice"));
    }

    [Fact]
    public void TheAdmin_VoidsAnInvoice_WithAReason()
    {
        _auth.SetRoles(Roles.Admin);
        var invoice = FakeBillingApi.Invoice("B0200000004", 3500m);
        _api.Account = _api.Account with { Invoices = [invoice] };
        var cut = RenderPage();

        cut.InvokeAsync(() => cut.Find(".void-invoice").Click());
        Assert.Contains("El NCF queda usado", cut.Find(".void-warning").TextContent, StringComparison.Ordinal);
        cut.InvokeAsync(() => cut.Find(".void-form").Submit());
        Assert.Empty(_api.InvoiceVoids);
        Assert.Contains("Escribe el motivo", cut.Find(".void-form .form-error").TextContent, StringComparison.Ordinal);

        cut.InvokeAsync(() => cut.Find(".void-form textarea").Input("  Datos del cliente erróneos "));
        cut.InvokeAsync(() => cut.Find(".void-form").Submit());

        Assert.Equal((invoice.Id, "Datos del cliente erróneos"), Assert.Single(_api.InvoiceVoids));
        cut.WaitForAssertion(() => Assert.Contains("Anulado", cut.Find(".invoices-table tr.voided").TextContent, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".void-form"));
    }
}
