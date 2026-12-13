using Bunit;
using Dentology.Client.Features.Billing;
using Dentology.Client.Shared;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Billing;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Billing;

public class CashClosingPageTests : SpanishTestContext
{
    private readonly FakeBillingApi _api = new();

    public CashClosingPageTests()
    {
        Services.AddSingleton<IBillingApi>(_api);
        JSInterop.SetupVoid(BrowserFiles.SaveFunction, _ => true);
        JSInterop.SetupVoid("print");
        AddAuthorization().SetAuthorized("Laura Peña").SetRoles(Roles.Receptionist);
    }

    private static AngleSharp.Dom.IElement Counted(IRenderedComponent<CashClosingPage> cut) => cut.FindAll(".count-card input")[0];

    private static void Confirm(IRenderedComponent<CashClosingPage> cut)
        => cut.InvokeAsync(() => cut.FindAll("button").Single(b => b.TextContent.Trim() == "Confirmar cierre").Click());

    [Fact]
    public void TheShift_IsSummedByPaymentMethod()
    {
        var cut = Render<CashClosingPage>();

        var rows = cut.FindAll(".by-method tbody tr").Select(r => r.TextContent.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).ToList();
        Assert.Equal(["Efectivo", "2", "RD$ 4,000.00"], rows[0]);
        Assert.Equal(["Tarjeta", "0", "RD$ 0.00"], rows[1]);
        Assert.Equal(["Transferencia", "1", "RD$ 1,500.00"], rows[2]);
        Assert.Contains("RD$ 5,500.00", cut.Find(".by-method tfoot").TextContent, StringComparison.Ordinal);
        Assert.Contains("RD$ 6,000.00", cut.Find(".count-card dd.total").TextContent, StringComparison.Ordinal);
        Assert.Contains("Caja · 10 DIC 2026", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void TheDifference_FollowsTheCountedCash()
    {
        var cut = Render<CashClosingPage>();
        Assert.Equal("Escribe el efectivo contado", cut.FindAll(".kpi-hint")[2].TextContent);

        cut.InvokeAsync(() => Counted(cut).Input("6000"));
        Assert.Equal("✓ La caja cuadra", cut.FindAll(".kpi-hint")[2].TextContent);
        Assert.Equal("RD$ 0.00", cut.Find(".kpi-value.difference").TextContent);

        cut.InvokeAsync(() => Counted(cut).Input("5,800"));
        Assert.Equal("Falta efectivo", cut.FindAll(".kpi-hint")[2].TextContent);
        Assert.Equal("−RD$ 200.00", cut.Find(".kpi-value.difference").TextContent);
    }

    [Fact]
    public void ABalancedCash_ClosesTheShift()
    {
        var session = _api.Session!;
        var cut = Render<CashClosingPage>();
        cut.InvokeAsync(() => Counted(cut).Input("6000"));

        Confirm(cut);

        var (id, request) = Assert.Single(_api.Closed);
        Assert.Equal((session.Id, 6000m, (string?)null), (id, request.CountedCash, request.Notes));
        cut.WaitForAssertion(() => Assert.Contains("Turno cerrado por Laura Peña", cut.Find(".alert-success").TextContent, StringComparison.Ordinal));
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Trim() == "Confirmar cierre");
    }

    [Fact]
    public void ADifference_NeedsAnObservation()
    {
        var cut = Render<CashClosingPage>();
        cut.InvokeAsync(() => Counted(cut).Input("5800"));

        Confirm(cut);

        Assert.Empty(_api.Closed);
        Assert.Contains("Explica la diferencia", cut.Find(".form-error").TextContent, StringComparison.Ordinal);

        cut.InvokeAsync(() => cut.Find(".count-card textarea").Input("Cambio entregado de más"));
        Assert.Empty(cut.FindAll(".count-card .form-error"));
        Confirm(cut);

        Assert.Equal("Cambio entregado de más", Assert.Single(_api.Closed).Request.Notes);
    }

    [Fact]
    public void TheShiftPayments_CanBeListed()
    {
        _api.Payments.Add(FakeBillingApi.Payment("RC-000001", 4000m, PaymentMethods.Cash));
        var cut = Render<CashClosingPage>();

        cut.InvokeAsync(() => cut.Find(".show-payments").Click());

        Assert.Single(cut.FindAll(".payments-table tbody tr"));
    }

    [Fact]
    public void TheSummary_CanBePrinted()
    {
        var cut = Render<CashClosingPage>();

        cut.InvokeAsync(() => cut.FindAll("button").Single(b => b.TextContent.Trim() == "Imprimir resumen").Click());

        JSInterop.VerifyInvoke("print");
    }

    [Fact]
    public void WithoutAnOpenShift_ThereIsNothingToClose()
    {
        _api.Session = null;

        var cut = Render<CashClosingPage>();

        Assert.Contains("No tienes un turno de caja abierto", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".kpi"));
    }
}
