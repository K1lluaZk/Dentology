using System.Net;
using Bunit;
using Dentology.Client.Features.Billing;
using Dentology.Client.Shared;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Billing;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Billing;

public class RecordPaymentPageTests : SpanishTestContext
{
    private readonly FakeBillingApi _api = new();

    public RecordPaymentPageTests()
    {
        Services.AddSingleton<IBillingApi>(_api);
        JSInterop.SetupVoid(BrowserFiles.SaveFunction, _ => true);
        AddAuthorization().SetAuthorized("Laura Peña").SetRoles(Roles.Receptionist);
    }

    private IRenderedComponent<RecordPaymentPage> RenderPage(Guid? appointmentId = null)
    {
        var uri = $"caja/cobrar/{FakeBillingApi.PatientId}" + (appointmentId is { } id ? $"?cita={id}" : "");
        Services.GetRequiredService<NavigationManager>().NavigateTo(uri);
        return Render<RecordPaymentPage>(p => p.Add(x => x.PatientId, FakeBillingApi.PatientId));
    }

    private static AngleSharp.Dom.IElement Button(IRenderedComponent<RecordPaymentPage> cut, string text)
        => cut.FindAll("button").First(b => b.TextContent.Trim() == text);

    private static void Submit(IRenderedComponent<RecordPaymentPage> cut)
        => cut.InvokeAsync(() => cut.FindAll("button.btn-primary").Single(b => b.TextContent.Trim() == "Registrar pago").Click());

    private static AngleSharp.Dom.IElement AmountInput(IRenderedComponent<RecordPaymentPage> cut) => cut.FindAll(".payment-form input")[0];

    [Fact]
    public void EveryPendingCharge_IsSelected_AndTheAmountIsTheirBalance()
    {
        var cut = RenderPage();

        Assert.Equal(2, cut.FindAll(".charges-table tbody input:checked").Count);
        Assert.Equal("RD$ 5,000.00", cut.Find(".selected-total").TextContent);
        Assert.Equal("5000.00", AmountInput(cut).GetAttribute("value"));
        Assert.Contains("Abonado RD$ 1,000.00", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Paciente HC-0001", cut.Find(".patient-card").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void FromTheAgenda_OnlyThatVisitIsSelected()
    {
        var cut = RenderPage(FakeBillingApi.VisitA);

        var checkedBox = Assert.Single(cut.FindAll(".charges-table tbody input:checked"));
        Assert.Equal("Restauración con resina", checkedBox.GetAttribute("aria-label"));
        Assert.Equal("3500.00", AmountInput(cut).GetAttribute("value"));
    }

    [Fact]
    public void UnselectingACharge_UpdatesTheTotalAndAmount()
    {
        var cut = RenderPage();

        cut.InvokeAsync(() => cut.FindAll(".charges-table tbody input")[1].Change(false));

        Assert.Equal("RD$ 3,500.00", cut.Find(".selected-total").TextContent);
        Assert.Equal("3500.00", AmountInput(cut).GetAttribute("value"));
    }

    [Fact]
    public void ASmallerAmount_ShowsThePartialPaymentHint()
    {
        var cut = RenderPage(FakeBillingApi.VisitA);

        cut.InvokeAsync(() => AmountInput(cut).Input("2000"));

        Assert.Contains("Abono parcial.", cut.Find(".partial-hint").TextContent, StringComparison.Ordinal);
        Assert.Equal("RD$ 3,000.00", cut.Find(".remaining").TextContent);
    }

    [Fact]
    public void APartialCashPayment_IsRecorded_AndTheReceiptDownloaded()
    {
        var cut = RenderPage(FakeBillingApi.VisitA);
        cut.InvokeAsync(() => AmountInput(cut).Input("2,000"));

        Submit(cut);

        var request = Assert.Single(_api.Recorded);
        Assert.Equal((FakeBillingApi.PatientId, FakeBillingApi.BranchId, 2000m, PaymentMethods.Cash), (request.PatientId, request.BranchId, request.Amount, request.Method));
        Assert.Equal([FakeBillingApi.Resin.Id], request.ChargeIds);
        Assert.Null(request.Reference);
        cut.WaitForAssertion(() => Assert.Contains("Pago registrado · RC-000001", cut.Find(".payment-done").TextContent, StringComparison.Ordinal));
        Assert.Contains("Saldo del paciente: RD$ 3,000.00", cut.Find(".payment-done").TextContent, StringComparison.Ordinal);
        var download = JSInterop.VerifyInvoke(BrowserFiles.SaveFunction);
        Assert.Equal("recibo-RC-000001.pdf", download.Arguments[0]);
        Assert.Equal("application/pdf", download.Arguments[1]);
    }

    [Fact]
    public void ACardPayment_NeedsTheApprovalNumber()
    {
        var cut = RenderPage();
        cut.InvokeAsync(() => Button(cut, "Tarjeta").Click());

        Submit(cut);

        Assert.Empty(_api.Recorded);
        Assert.Contains("Escribe el número de aprobación o referencia.", cut.Markup, StringComparison.Ordinal);

        cut.InvokeAsync(() => cut.FindAll(".payment-form input")[2].Change("AP-778812"));
        cut.InvokeAsync(() => cut.FindAll(".payment-form input[type=checkbox]")[0].Change(false));
        Submit(cut);

        var request = Assert.Single(_api.Recorded);
        Assert.Equal((PaymentMethods.Card, "AP-778812", 5000m), (request.Method, request.Reference, request.Amount));
        Assert.Empty(_api.ReceiptRequests);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("abc")]
    [InlineData("12.345")]
    [InlineData("7000")]
    public void AnInvalidAmount_IsNotSent(string amount)
    {
        var cut = RenderPage();
        cut.InvokeAsync(() => AmountInput(cut).Input(amount));

        Submit(cut);

        Assert.Empty(_api.Recorded);
        Assert.NotNull(cut.Find(".payment-form .form-error"));
    }

    [Fact]
    public void WithoutAnOpenShift_ThePaymentCannotBeRecorded()
    {
        _api.Session = null;

        var cut = RenderPage();

        Assert.Contains("No tienes un turno de caja abierto", cut.Find(".alert-error").TextContent, StringComparison.Ordinal);
        Assert.True(cut.FindAll("button.btn-primary").Single(b => b.TextContent.Trim() == "Registrar pago").HasAttribute("disabled"));
    }

    [Fact]
    public void AnApiError_IsShownInSpanish()
    {
        _api.Error = FakeBillingApi.Problem(HttpStatusCode.BadRequest, BillingErrorCodes.InvalidCharges);
        var cut = RenderPage();

        Submit(cut);

        cut.WaitForAssertion(() => Assert.Contains("Algunos cargos ya no están pendientes", cut.Find(".alert-error").TextContent, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".payment-done"));
    }

    [Fact]
    public void APatientWithoutDebt_HasNothingToPay()
    {
        _api.Account = _api.Account with { Balance = 0m, Charges = [] };

        var cut = RenderPage();

        Assert.Contains("Este paciente no tiene cargos pendientes.", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".payment-form"));
    }
}
