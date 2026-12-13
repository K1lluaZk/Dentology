using System.Net;
using Bunit;
using Dentology.Client.Features.Billing;
using Dentology.Client.Shared;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Billing;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Billing;

public class CashRegisterPageTests : SpanishTestContext
{
    private readonly FakeBillingApi _api = new();

    public CashRegisterPageTests()
    {
        Services.AddSingleton<IBillingApi>(_api);
        JSInterop.SetupVoid(BrowserFiles.SaveFunction, _ => true);
        AddAuthorization().SetAuthorized("Laura Peña").SetRoles(Roles.Receptionist);
    }

    [Fact]
    public void AnOpenShift_ShowsItsTotals_TheQueue_AndItsPayments()
    {
        _api.Payments.Add(FakeBillingApi.Payment("RC-000001", 4000m, PaymentMethods.Cash));
        _api.Payments.Add(FakeBillingApi.Payment("RC-000002", 1500m, PaymentMethods.Transfer, "TR-1"));

        var cut = Render<CashRegisterPage>();

        var kpis = cut.FindAll(".kpi");
        Assert.Contains("RD$ 5,500.00", kpis[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("RD$ 6,000.00", kpis[1].TextContent, StringComparison.Ordinal);
        Assert.Contains("Cobros RD$ 4,000.00 + fondo RD$ 2,000.00", kpis[1].TextContent, StringComparison.Ordinal);
        var pending = Assert.Single(cut.FindAll("section[aria-label='Por cobrar'] tbody tr"));
        Assert.Contains("RD$ 5,000.00", pending.TextContent, StringComparison.Ordinal);
        Assert.Equal($"caja/cobrar/{FakeBillingApi.PatientId}?sede={FakeBillingApi.BranchId}", pending.QuerySelector("a")!.GetAttribute("href"));
        var payments = cut.FindAll(".payments-table tbody tr");
        Assert.Equal(["RC-000002", "RC-000001"], payments.Select(r => r.QuerySelector("strong")!.TextContent));
        Assert.Contains("Transferencia", payments[0].TextContent, StringComparison.Ordinal);
        Assert.NotNull(cut.Find($"a[href='caja/cierre?sede={FakeBillingApi.BranchId}']"));
    }

    [Fact]
    public void AReceipt_IsDownloaded()
    {
        var payment = FakeBillingApi.Payment("RC-000007", 4000m, PaymentMethods.Cash);
        _api.Payments.Add(payment);
        var cut = Render<CashRegisterPage>();

        cut.InvokeAsync(() => cut.Find(".payments-table button").Click());

        Assert.Equal([payment.Id], _api.ReceiptRequests);
        Assert.Equal("recibo-RC-000007.pdf", JSInterop.VerifyInvoke(BrowserFiles.SaveFunction).Arguments[0]);
    }

    [Fact]
    public void WithoutAShift_TheCashierOpensOne()
    {
        _api.Session = null;
        var cut = Render<CashRegisterPage>();
        Assert.Empty(cut.FindAll(".kpi"));
        Assert.Empty(cut.FindAll("a[href^='caja/cierre']"));

        cut.InvokeAsync(() => cut.Find(".open-form input").Change("2,000"));
        cut.InvokeAsync(() => cut.Find(".open-form button").Click());

        var request = Assert.Single(_api.Opened);
        Assert.Equal((FakeBillingApi.BranchId, 2000m), (request.BranchId, request.OpeningFloat));
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".kpi").Count));
    }

    [Fact]
    public void AnInvalidOpeningFloat_IsNotSent()
    {
        _api.Session = null;
        var cut = Render<CashRegisterPage>();

        cut.InvokeAsync(() => cut.Find(".open-form input").Change("-5"));
        cut.InvokeAsync(() => cut.Find(".open-form button").Click());

        Assert.Empty(_api.Opened);
        Assert.Equal("Escribe un monto válido.", cut.Find(".form-error").TextContent);
    }

    [Fact]
    public void AShiftAlreadyOpened_ByTheSameCashier_IsExplained()
    {
        _api.Session = null;
        _api.Error = FakeBillingApi.Problem(HttpStatusCode.Conflict, BillingErrorCodes.CashSessionAlreadyOpen);
        var cut = Render<CashRegisterPage>();

        cut.InvokeAsync(() => cut.Find(".open-form button").Click());

        Assert.Equal("Ya tienes un turno de caja abierto en esta sede.", cut.Find(".alert-error").TextContent);
    }

    [Fact]
    public void NoDebts_ShowsAnEmptyQueue()
    {
        _api.Pending.Clear();

        var cut = Render<CashRegisterPage>();

        Assert.Contains("Ningún paciente tiene saldo pendiente.", cut.Markup, StringComparison.Ordinal);
    }
}
