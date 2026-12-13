using System.Net;
using Bunit;
using Dentology.Client.Features.Billing;
using Dentology.Client.Shared.Api;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Billing;
using Dentology.Contracts.Dtos.Clinics;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Billing;

public class FiscalSettingsPageTests : SpanishTestContext
{
    private readonly FakeFiscalSettingsApi _api = new();

    public FiscalSettingsPageTests()
    {
        Services.AddSingleton<IFiscalSettingsApi>(_api);
        AddAuthorization().SetAuthorized("Ana Admin").SetRoles(Roles.Admin);
    }

    [Fact]
    public void WithoutRnc_TheAdminIsWarned()
    {
        _api.Clinic = _api.Clinic with { TaxId = null };

        var cut = Render<FiscalSettingsPage>();

        Assert.Contains("Falta el RNC de la clínica", cut.Find(".fiscal-warning").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Ranges_ShowWhatIsLeft_AndWarnWhenLowOrExpiring()
    {
        _api.Sequences.Add(Sequence("Consumo", "B02", 1, 500, next: 491, remaining: 10, isLow: true, expiresSoon: false));
        _api.Sequences.Add(Sequence("CreditoFiscal", "B01", 1, 100, next: 101, remaining: 0, isLow: true, expiresSoon: false, usable: false));

        var cut = Render<FiscalSettingsPage>();

        var rows = cut.FindAll(".ranges tbody tr");
        Assert.Contains("B0200000491", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("Quedan pocos", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("Vigente", rows[0].QuerySelector(".state")!.TextContent, StringComparison.Ordinal);
        Assert.Contains("Agotada", rows[1].QuerySelector(".state")!.TextContent, StringComparison.Ordinal);
        Assert.Contains("La secuencia B02 tiene 10 números disponibles", Assert.Single(cut.FindAll(".fiscal-warning")).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void AddingARange_SendsItAndListsIt()
    {
        var cut = Render<FiscalSettingsPage>();
        cut.InvokeAsync(() => cut.Find(".range-type").Change(FiscalReceiptTypeNames.CreditoFiscal));
        cut.InvokeAsync(() => cut.Find(".range-from").Change("1"));
        cut.InvokeAsync(() => cut.Find(".range-to").Change("250"));
        cut.InvokeAsync(() => cut.Find(".range-expires").Change("2027-12-31"));

        cut.InvokeAsync(() => cut.Find(".add-range form").Submit());

        var added = Assert.Single(_api.Added);
        Assert.Equal((FiscalReceiptTypeNames.CreditoFiscal, 1, 250, new DateOnly(2027, 12, 31)), (added.Type, added.From, added.To, added.ExpiresOn));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ranges tbody tr")));
    }

    [Fact]
    public void AWrongRange_IsStoppedHere()
    {
        var cut = Render<FiscalSettingsPage>();
        cut.InvokeAsync(() => cut.Find(".range-from").Change("50"));
        cut.InvokeAsync(() => cut.Find(".range-to").Change("10"));
        cut.InvokeAsync(() => cut.Find(".range-expires").Change("2027-12-31"));

        cut.InvokeAsync(() => cut.Find(".add-range form").Submit());

        Assert.Empty(_api.Added);
        Assert.Contains("Revisa el rango", cut.Find(".add-range .alert-error").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void AnOverlap_TheApiRefuses_IsExplained()
    {
        _api.Error = new ApiError(HttpStatusCode.BadRequest, FiscalErrorCodes.FiscalRangeOverlap, new Dictionary<string, System.Text.Json.JsonElement>());
        var cut = Render<FiscalSettingsPage>();
        cut.InvokeAsync(() => cut.Find(".range-from").Change("1"));
        cut.InvokeAsync(() => cut.Find(".range-to").Change("10"));
        cut.InvokeAsync(() => cut.Find(".range-expires").Change("2027-12-31"));

        cut.InvokeAsync(() => cut.Find(".add-range form").Submit());

        Assert.Contains("comparte números", cut.Find(".add-range .alert-error").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void TheRnc_IsSavedAsDigits()
    {
        var cut = Render<FiscalSettingsPage>();
        cut.InvokeAsync(() => cut.Find(".rnc").Change("1-31-12345-6"));

        cut.InvokeAsync(() => cut.Find(".clinic-rnc form").Submit());

        Assert.Equal("131123456", Assert.Single(_api.Updates).TaxId);
        Assert.Equal("Datos guardados.", cut.Find(".saved").TextContent);
    }

    [Fact]
    public void AWrongRnc_IsStoppedHere()
    {
        var cut = Render<FiscalSettingsPage>();
        cut.InvokeAsync(() => cut.Find(".rnc").Change("12345"));

        cut.InvokeAsync(() => cut.Find(".clinic-rnc form").Submit());

        Assert.Empty(_api.Updates);
        Assert.Contains("9 dígitos", cut.Find(".clinic-rnc .form-error").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void RetiringARange_StopsIt()
    {
        var sequence = Sequence("Consumo", "B02", 1, 500, next: 10, remaining: 491, isLow: false, expiresSoon: false);
        _api.Sequences.Add(sequence);
        var cut = Render<FiscalSettingsPage>();

        cut.InvokeAsync(() => cut.Find(".retire").Click());

        Assert.Equal(sequence.Id, Assert.Single(_api.Retired));
        cut.WaitForAssertion(() => Assert.Contains("Retirada", cut.Find(".ranges .state").TextContent, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".retire"));
    }

    private static FiscalSequenceDto Sequence(string type, string prefix, int from, int to, int next, int remaining, bool isLow, bool expiresSoon, bool usable = true)
        => new(Guid.NewGuid(), type, prefix, from, to, next, next - from, remaining, new DateOnly(2027, 12, 31), true, usable, isLow, expiresSoon,
            usable ? $"{prefix}{next:00000000}" : null);
}

internal sealed class FakeFiscalSettingsApi : IFiscalSettingsApi
{
    public ClinicDto Clinic { get; set; } = new(Guid.NewGuid(), "Clínica Sonrisa", "130000001");

    public List<FiscalSequenceDto> Sequences { get; } = [];

    public List<AddFiscalSequenceRequest> Added { get; } = [];

    public List<UpdateClinicRequest> Updates { get; } = [];

    public List<Guid> Retired { get; } = [];

    public ApiError? Error { get; set; }

    public Task<ApiResult<ClinicDto>> GetClinicAsync(CancellationToken cancellationToken = default) => Ok(Clinic);

    public Task<ApiResult<ClinicDto>> UpdateClinicAsync(UpdateClinicRequest request, CancellationToken cancellationToken = default)
    {
        Updates.Add(request);
        Clinic = Clinic with { Name = request.Name, TaxId = request.TaxId };
        return Ok(Clinic);
    }

    public Task<ApiResult<List<FiscalSequenceDto>>> GetSequencesAsync(CancellationToken cancellationToken = default) => Ok(Sequences.ToList());

    public Task<ApiResult<FiscalSequenceDto>> AddSequenceAsync(AddFiscalSequenceRequest request, CancellationToken cancellationToken = default)
    {
        Added.Add(request);
        if (Error is { } error)
        {
            Error = null;
            return Task.FromResult(ApiResult.Fail<FiscalSequenceDto>(error));
        }

        var prefix = FiscalReceiptTypeNames.Prefix(request.Type);
        var sequence = new FiscalSequenceDto(Guid.NewGuid(), request.Type, prefix, request.From, request.To, request.From, 0, request.To - request.From + 1,
            request.ExpiresOn, true, true, false, false, $"{prefix}{request.From:00000000}");
        Sequences.Add(sequence);
        return Ok(sequence);
    }

    public Task<ApiResult<FiscalSequenceDto>> RetireSequenceAsync(Guid sequenceId, CancellationToken cancellationToken = default)
    {
        Retired.Add(sequenceId);
        var index = Sequences.FindIndex(s => s.Id == sequenceId);
        Sequences[index] = Sequences[index] with { IsActive = false, IsUsable = false, NextNcf = null };
        return Ok(Sequences[index]);
    }

    private static Task<ApiResult<T>> Ok<T>(T value) => Task.FromResult(ApiResult.Ok(value));
}
