using Bunit;
using Bunit.TestDoubles;
using Dentology.Client.Features.Billing;
using Dentology.Client.Shared;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Billing;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Billing;

/// <summary>Sprints 14–15 at the cash register: voids by the admin, one shift per cashier, the closing report.</summary>
public class ShiftVoidTests : SpanishTestContext
{
    private readonly FakeBillingApi _api = new();
    private readonly BunitAuthorizationContext _auth;

    public ShiftVoidTests()
    {
        Services.AddSingleton<IBillingApi>(_api);
        JSInterop.SetupVoid(BrowserFiles.SaveFunction, _ => true).SetVoidResult();
        JSInterop.SetupVoid("print");
        _auth = AddAuthorization();
        _auth.SetAuthorized("Laura Peña").SetRoles(Roles.Receptionist);
        _api.Payments.Add(FakeBillingApi.Payment("RC-000001", 4000m, PaymentMethods.Cash));
    }

    [Fact]
    public void TheReceptionist_CannotVoidAPayment()
    {
        var cut = Render<CashRegisterPage>();

        Assert.Single(cut.FindAll(".payments-table tbody tr"));
        Assert.Empty(cut.FindAll(".void-payment"));
    }

    [Fact]
    public void TheAdmin_VoidsAPayment_WithAReason()
    {
        _auth.SetRoles(Roles.Admin);
        var payment = _api.Payments[0];
        var cut = Render<CashRegisterPage>();

        cut.InvokeAsync(() => cut.Find(".void-payment").Click());
        Assert.Contains("RC-000001 por RD$ 4,000.00", cut.Find(".void-warning").TextContent, StringComparison.Ordinal);
        cut.InvokeAsync(() => cut.Find(".void-form textarea").Input("Cobro duplicado"));
        cut.InvokeAsync(() => cut.Find(".void-form").Submit());

        Assert.Equal((payment.Id, "Cobro duplicado"), Assert.Single(_api.PaymentVoids));
        cut.WaitForAssertion(() => Assert.Contains("Motivo: Cobro duplicado · por Ana Admin", cut.Find(".payments-table tr.voided").TextContent, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".void-payment"));
    }

    [Fact]
    public void AVoidTheApiRefuses_StaysOpen_WithTheReason()
    {
        _auth.SetRoles(Roles.Admin);
        _api.Error = FakeBillingApi.Problem(System.Net.HttpStatusCode.Conflict, BillingErrorCodes.CashSessionClosed);
        var cut = Render<CashRegisterPage>();

        cut.InvokeAsync(() => cut.Find(".void-payment").Click());
        cut.InvokeAsync(() => cut.Find(".void-form textarea").Input("Tarde"));
        cut.InvokeAsync(() => cut.Find(".void-form").Submit());

        Assert.Contains("ya está cerrado", cut.Find(".void-form .form-error").TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".payments-table tr.voided"));
    }

    [Fact]
    public void OtherCashiersOpenShifts_AreListed()
    {
        var pedro = FakeBillingApi.OpenSession(500m, 1000m, 0m, 0m) with { OpenedBy = "Pedro Ruiz", CanClose = false };
        _api.OtherOpen.Add(pedro);

        var cut = Render<CashRegisterPage>();

        var row = cut.Find(".other-shifts tbody tr");
        Assert.Contains("Pedro Ruiz", row.TextContent, StringComparison.Ordinal);
        Assert.Contains("RD$ 1,500.00", row.TextContent, StringComparison.Ordinal);
        var link = row.QuerySelector("a")!;
        Assert.Equal(("Ver turno", $"caja/cierre?turno={pedro.Id}"), (link.TextContent, link.GetAttribute("href")));
    }

    [Fact]
    public void AnotherCashiersShift_IsShown_ButNotClosedHere()
    {
        var pedro = FakeBillingApi.OpenSession(500m, 1000m, 0m, 0m) with { OpenedBy = "Pedro Ruiz", CanClose = false };
        _api.Sessions[pedro.Id] = pedro;
        Services.GetRequiredService<NavigationManager>().NavigateTo($"caja/cierre?turno={pedro.Id}");

        var cut = Render<CashClosingPage>();

        Assert.Contains("Pedro Ruiz", cut.Find(".info-strip").TextContent, StringComparison.Ordinal);
        Assert.Contains("Este turno es de Pedro Ruiz", cut.Find(".not-yours").TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".count-card input"));
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Trim() == "Confirmar cierre");
    }

    [Fact]
    public void TheClosing_ListsVoidedPayments_AndTheShiftsInvoices()
    {
        _api.Payments.Add(FakeBillingApi.Payment("RC-000002", 500m, PaymentMethods.Cash) with { Status = "Voided", VoidReason = "Monto equivocado", VoidedBy = "Ana Admin" });
        _api.Session = _api.Session! with { VoidedCount = 1, VoidedTotal = 500m, InvoiceCount = 2, InvoiceTotal = 6000m };
        _api.SessionInvoices.AddRange([FakeBillingApi.Invoice("B0200000001", 3500m), FakeBillingApi.Invoice("B0200000002", 2500m)]);

        var cut = Render<CashClosingPage>();

        var voided = cut.Find(".voided-card");
        Assert.Contains("RC-000002", voided.TextContent, StringComparison.Ordinal);
        Assert.Contains("No cuentan en el total ni en el efectivo esperado (RD$ 500.00)", voided.TextContent, StringComparison.Ordinal);
        Assert.Contains("NCF del B0200000001 al B0200000002 · facturas vigentes por RD$ 6,000.00", cut.Find(".shift-invoices").TextContent, StringComparison.Ordinal);
        Assert.Equal(2, cut.FindAll(".shift-invoices tbody tr").Count);
    }

    [Fact]
    public void TheClosingReport_IsDownloadedAsPdf()
    {
        var cut = Render<CashClosingPage>();

        cut.InvokeAsync(() => cut.Find(".report-pdf").Click());

        Assert.Equal(_api.Session!.Id, Assert.Single(_api.ReportRequests));
        Assert.Contains(JSInterop.Invocations, i => i.Identifier == BrowserFiles.SaveFunction && ((string)i.Arguments[0]!).StartsWith("cierre-caja-2026-12-10", StringComparison.Ordinal));
    }
}
