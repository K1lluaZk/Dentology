using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dentology.Contracts.Dtos.Billing;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Contracts.Dtos.Clinics;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Domain.Identity;

namespace Dentology.API.IntegrationTests;

/// <summary>
/// Sprints 14–15 end to end: NCF ranges, invoices with and without a payment, voids that need the admin and a
/// reason, and one cash shift per cashier with its closing report. Camila owes RD$ 6,000 (resin 3,500 + cleaning 2,500).
/// </summary>
public sealed class FiscalEndpointsTests : IAsyncLifetime, IDisposable
{
    private static readonly TimeZoneInfo BranchZone = TimeZoneInfo.FindSystemTimeZoneById("America/Santo_Domingo");
    private readonly DentologyApiFactory _factory = new();
    private TestData _data = null!;
    private HttpClient _admin = null!;
    private HttpClient _reception = null!;
    private HttpClient _dentist = null!;
    private PatientDto _camila = null!;
    private AppointmentDto _appointment = null!;
    private List<ChargeDto> _charges = null!;

    private DateOnly NextYear => DateOnly.FromDateTime(DateTime.UtcNow).AddYears(1);

    public async Task InitializeAsync()
    {
        _data = await TestData.SeedAsync(_factory);
        _admin = await TestData.SignedInClientAsync(_factory, UserRole.Admin);
        _reception = await TestData.SignedInClientAsync(_factory, UserRole.Receptionist);
        _dentist = await TestData.SignedInClientAsync(_factory, UserRole.Dentist);
        _camila = (await (await _reception.PostAsJsonAsync("/api/patients", new SavePatientRequest
        {
            FirstName = "Camila",
            LastName = "Vargas",
            Phone = "809-555-0118",
        })).Content.ReadFromJsonAsync<PatientDto>())!;
        var resin = await ProcedureAsync("RES-01", "Restauración con resina", 3500m);
        var cleaning = await ProcedureAsync("PRO-01", "Limpieza", 2500m);
        _appointment = await VisitAsync(new SaveClinicalNoteRequest
        {
            BaseVersion = 0,
            TreatmentDone = "Resina en 46 y limpieza",
            Procedures =
            [
                new NoteProcedureRequest { ProcedureId = resin.Id, Tooth = 46, Quantity = 1 },
                new NoteProcedureRequest { ProcedureId = cleaning.Id, Quantity = 1 },
            ],
        });
        _charges = [.. (await AccountAsync()).Charges.OrderBy(c => c.Code, StringComparer.Ordinal)];
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose()
    {
        _admin.Dispose();
        _reception.Dispose();
        _dentist.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Admin_ManagesNcfRanges()
    {
        var added = await AddRangeAsync(FiscalReceiptTypeNames.Consumo, 1, 500);

        Assert.Equal(("B02", 500, "B0200000001", true), (added.Prefix, added.Remaining, added.NextNcf, added.IsUsable));
        Assert.Equal(FiscalErrorCodes.FiscalRangeOverlap, await CodeAsync(await PostRangeAsync(FiscalReceiptTypeNames.Consumo, 500, 900)));
        Assert.Equal(HttpStatusCode.Created, (await PostRangeAsync(FiscalReceiptTypeNames.CreditoFiscal, 1, 500)).StatusCode);
        Assert.Equal(FiscalErrorCodes.InvalidFiscalRange, await CodeAsync(await PostRangeAsync(FiscalReceiptTypeNames.Consumo, 900, 800)));
        Assert.Equal(FiscalErrorCodes.InvalidFiscalRange,
            await CodeAsync(await PostRangeAsync(FiscalReceiptTypeNames.Consumo, 900, 1000, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-2))));
        Assert.Equal(FiscalErrorCodes.InvalidReceiptType, await CodeAsync(await PostRangeAsync("B03", 1, 10)));
        var listed = (await _admin.GetFromJsonAsync<List<FiscalSequenceDto>>("/api/fiscal-sequences"))!;
        Assert.Equal(["CreditoFiscal", "Consumo"], listed.Select(s => s.Type));

        var retired = (await (await _admin.PostAsync($"/api/fiscal-sequences/{added.Id}/retire", null)).Content.ReadFromJsonAsync<FiscalSequenceDto>())!;
        Assert.False(retired.IsUsable);
        var types = (await _reception.GetFromJsonAsync<List<ReceiptTypeOptionDto>>("/api/invoices/receipt-types"))!;
        Assert.Equal([false, true, false, false], types.Select(t => t.Available));
        Assert.Equal(["Consumo", "CreditoFiscal", "RegimenEspecial", "Gubernamental"], types.Select(t => t.Type));
    }

    [Fact]
    public async Task OnlyTheAdmin_ManagesRanges()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await _reception.GetAsync("/api/fiscal-sequences")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _reception.PostAsJsonAsync("/api/fiscal-sequences", Range(FiscalReceiptTypeNames.Consumo, 1, 10))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _dentist.GetAsync("/api/invoices/receipt-types")).StatusCode);
    }

    [Fact]
    public async Task AnInvoice_NeedsTheClinicsRnc_AndAUsableRange()
    {
        await AddRangeAsync(FiscalReceiptTypeNames.Consumo, 1, 10);
        Assert.Equal(FiscalErrorCodes.ClinicTaxIdRequired, await CodeAsync(await IssueAsync(FiscalReceiptTypeNames.Consumo)));

        await SetClinicRncAsync();
        Assert.Equal(FiscalErrorCodes.NoFiscalSequence, await CodeAsync(await IssueAsync(FiscalReceiptTypeNames.CreditoFiscal, taxId: "131123456")));
        Assert.Equal(HttpStatusCode.Created, (await IssueAsync(FiscalReceiptTypeNames.Consumo)).StatusCode);
    }

    [Fact]
    public async Task PayingWithAnInvoice_TakesTheNextNcf_InTheSameCommit()
    {
        await FiscalSetupAsync();
        await OpenAsync(0m);
        var request = Payment(6000m);
        request.Invoice = new InvoiceOptions { Type = FiscalReceiptTypeNames.Consumo };

        var payment = (await (await _reception.PostAsJsonAsync("/api/payments", request)).Content.ReadFromJsonAsync<PaymentDto>())!;

        Assert.Equal("B0200000001", payment.InvoiceNcf);
        var account = await AccountAsync();
        Assert.All(account.Charges, c => Assert.Equal("B0200000001", c.InvoiceNcf));
        var invoice = Assert.Single(account.Invoices);
        Assert.Equal(("Camila Vargas", 6000m, "Issued", payment.Id, payment.CashSessionId), (invoice.CustomerName, invoice.Total, invoice.Status, invoice.PaymentId, invoice.CashSessionId));
        Assert.Equal(["PRO-01", "RES-01"], invoice.Lines.Select(l => l.Code));
        Assert.Equal(FiscalErrorCodes.ChargesAlreadyInvoiced, await CodeAsync(await IssueAsync(FiscalReceiptTypeNames.Consumo)));
        var pdf = await _reception.GetAsync($"/api/invoices/{invoice.Id}/pdf");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(await pdf.Content.ReadAsByteArrayAsync())[..4], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARefusedPayment_TakesNoNcf()
    {
        await FiscalSetupAsync();
        await OpenAsync(0m);
        var request = Payment(6000m);
        request.Invoice = new InvoiceOptions { Type = FiscalReceiptTypeNames.CreditoFiscal };

        Assert.Equal(FiscalErrorCodes.CustomerTaxIdRequired, await CodeAsync(await _reception.PostAsJsonAsync("/api/payments", request)));
        request.Invoice.CustomerTaxId = "131-12";
        Assert.Equal(FiscalErrorCodes.InvalidCustomerTaxId, await CodeAsync(await _reception.PostAsJsonAsync("/api/payments", request)));
        Assert.Equal(6000m, (await AccountAsync()).Balance);

        request.Invoice.CustomerTaxId = "131-12345-6";
        request.Invoice.CustomerName = "Seguros Vargas SRL";
        var paid = (await (await _reception.PostAsJsonAsync("/api/payments", request)).Content.ReadFromJsonAsync<PaymentDto>())!;
        Assert.Equal("B0100000001", paid.InvoiceNcf);
        var invoice = Assert.Single((await AccountAsync()).Invoices);
        Assert.Equal(("Seguros Vargas SRL", "131123456"), (invoice.CustomerName, invoice.CustomerTaxId));
    }

    [Fact]
    public async Task Ncfs_HaveNoGapsOrDuplicates_EvenAtOnce()
    {
        await FiscalSetupAsync();

        var responses = await Task.WhenAll(_charges.Select(c => IssueAsync(FiscalReceiptTypeNames.Consumo, chargeIds: [c.Id])));

        var issued = new List<InvoiceDto>();
        foreach (var response in responses)
        {
            Assert.True(response.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict, response.StatusCode.ToString());
            if (response.StatusCode == HttpStatusCode.Created)
            {
                issued.Add((await response.Content.ReadFromJsonAsync<InvoiceDto>())!);
            }
        }

        foreach (var charge in (await AccountAsync()).Charges.Where(c => c.InvoiceId is null))
        {
            issued.Add((await (await IssueAsync(FiscalReceiptTypeNames.Consumo, chargeIds: [charge.Id])).Content.ReadFromJsonAsync<InvoiceDto>())!);
        }

        Assert.Equal(["B0200000001", "B0200000002"], issued.Select(i => i.Ncf).Order(StringComparer.Ordinal));
        var range = Assert.Single((await _admin.GetFromJsonAsync<List<FiscalSequenceDto>>("/api/fiscal-sequences"))!, s => s.Type == FiscalReceiptTypeNames.Consumo);
        Assert.Equal((2, "B0200000003"), (range.Used, range.NextNcf));
    }

    [Fact]
    public async Task AUsedUpRange_IssuesNoMore()
    {
        await SetClinicRncAsync();
        await AddRangeAsync(FiscalReceiptTypeNames.Consumo, 7, 7);

        Assert.Equal("B0200000007", (await (await IssueAsync(FiscalReceiptTypeNames.Consumo, chargeIds: [_charges[0].Id])).Content.ReadFromJsonAsync<InvoiceDto>())!.Ncf);
        Assert.Equal(FiscalErrorCodes.NoFiscalSequence, await CodeAsync(await IssueAsync(FiscalReceiptTypeNames.Consumo, chargeIds: [_charges[1].Id])));
        var range = Assert.Single((await _admin.GetFromJsonAsync<List<FiscalSequenceDto>>("/api/fiscal-sequences"))!);
        Assert.Equal((0, true, null), (range.Remaining, range.IsLow, range.NextNcf));
    }

    [Fact]
    public async Task VoidingAnInvoice_NeedsTheAdminAndAReason_AndNeverReusesItsNcf()
    {
        await FiscalSetupAsync();
        var invoice = (await (await IssueAsync(FiscalReceiptTypeNames.Consumo)).Content.ReadFromJsonAsync<InvoiceDto>())!;
        var url = $"/api/invoices/{invoice.Id}/void";

        Assert.Equal(HttpStatusCode.Forbidden, (await _reception.PostAsJsonAsync(url, new VoidRequest { Reason = "Error" })).StatusCode);
        Assert.Equal(FiscalErrorCodes.VoidReasonRequired, await CodeAsync(await _admin.PostAsJsonAsync(url, new { reason = "   " })));
        var voided = (await (await _admin.PostAsJsonAsync(url, new VoidRequest { Reason = "Nombre del cliente equivocado" })).Content.ReadFromJsonAsync<InvoiceDto>())!;

        Assert.Equal(("Voided", "Nombre del cliente equivocado"), (voided.Status, voided.VoidReason));
        Assert.False(string.IsNullOrEmpty(voided.VoidedBy));
        Assert.Equal(FiscalErrorCodes.AlreadyVoided, await CodeAsync(await _admin.PostAsJsonAsync(url, new VoidRequest { Reason = "Otra vez" })));
        Assert.All((await AccountAsync()).Charges, c => Assert.Null(c.InvoiceNcf));
        var again = (await (await IssueAsync(FiscalReceiptTypeNames.Consumo)).Content.ReadFromJsonAsync<InvoiceDto>())!;
        Assert.Equal("B0200000002", again.Ncf);
        Assert.Equal(HttpStatusCode.OK, (await _reception.GetAsync($"/api/invoices/{invoice.Id}/pdf")).StatusCode);
    }

    [Fact]
    public async Task VoidingAPayment_GivesTheBalanceBack_AndTheClosingLeavesItOut()
    {
        var session = await OpenAsync(1000m);
        var cash = (await (await _reception.PostAsJsonAsync("/api/payments", Payment(4000m))).Content.ReadFromJsonAsync<PaymentDto>())!;
        var card = Payment(500m, PaymentMethods.Card, "AUT-1");
        card.ChargeIds = [.. (await AccountAsync()).Charges.Where(c => c.Balance > 0).Select(c => c.Id)];
        await _reception.PostAsJsonAsync("/api/payments", card);
        var url = $"/api/payments/{cash.Id}/void";

        Assert.Equal(HttpStatusCode.Forbidden, (await _reception.PostAsJsonAsync(url, new VoidRequest { Reason = "Error" })).StatusCode);
        Assert.Equal(FiscalErrorCodes.VoidReasonRequired, await CodeAsync(await _admin.PostAsJsonAsync(url, new { reason = "" })));
        var voided = (await (await _admin.PostAsJsonAsync(url, new VoidRequest { Reason = "Cobro duplicado" })).Content.ReadFromJsonAsync<PaymentDto>())!;

        Assert.Equal(("Voided", "Cobro duplicado"), (voided.Status, voided.VoidReason));
        Assert.Equal(5500m, (await AccountAsync()).Balance);
        Assert.Equal("Completed", (await _reception.GetFromJsonAsync<AppointmentDto>($"/api/appointments/{_appointment.Id}"))!.Status);
        Assert.Equal(FiscalErrorCodes.AlreadyVoided, await CodeAsync(await _admin.PostAsJsonAsync(url, new VoidRequest { Reason = "Otra vez" })));
        var register = (await _reception.GetFromJsonAsync<CashRegisterDto>($"/api/cash-register?branchId={_data.BranchA.Id}"))!;
        Assert.Equal((1, 500m, 1, 4000m, 1000m), (register.Session!.PaymentCount, register.Session.Total, register.Session.VoidedCount, register.Session.VoidedTotal, register.Session.ExpectedCash));
        var shiftPayments = (await _reception.GetFromJsonAsync<List<PaymentDto>>($"/api/cash-sessions/{session.Id}/payments"))!;
        Assert.Equal(["Voided", "Recorded"], shiftPayments.Select(p => p.Status));

        var closed = (await (await _reception.PostAsJsonAsync($"/api/cash-sessions/{session.Id}/close", new CloseCashSessionRequest { CountedCash = 1000m }))
            .Content.ReadFromJsonAsync<CashSessionDto>())!;
        Assert.Equal((1000m, 0m), (closed.ExpectedCash, closed.Difference));
        var receipt = await _reception.GetAsync($"/api/payments/{cash.Id}/receipt");
        Assert.Equal("application/pdf", receipt.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task APayment_IsVoidedOnlyWhileItsShiftIsOpen()
    {
        var session = await OpenAsync(0m);
        var payment = (await (await _reception.PostAsJsonAsync("/api/payments", Payment(1000m))).Content.ReadFromJsonAsync<PaymentDto>())!;
        await _reception.PostAsJsonAsync($"/api/cash-sessions/{session.Id}/close", new CloseCashSessionRequest { CountedCash = 1000m });

        var response = await _admin.PostAsJsonAsync($"/api/payments/{payment.Id}/void", new VoidRequest { Reason = "Tarde" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(BillingErrorCodes.CashSessionClosed, await CodeAsync(response));
        Assert.Equal(5000m, (await AccountAsync()).Balance);
    }

    [Fact]
    public async Task EachCashier_HasTheirOwnShift()
    {
        var mine = await OpenAsync(500m);
        var adminShift = await OpenAsync(200m, _admin);
        Assert.Equal(BillingErrorCodes.CashSessionAlreadyOpen,
            await CodeAsync(await _reception.PostAsJsonAsync("/api/cash-sessions", new OpenCashSessionRequest { BranchId = _data.BranchA.Id })));

        var paid = (await (await _reception.PostAsJsonAsync("/api/payments", Payment(1000m))).Content.ReadFromJsonAsync<PaymentDto>())!;
        Assert.Equal(mine.Id, paid.CashSessionId);
        var register = (await _reception.GetFromJsonAsync<CashRegisterDto>($"/api/cash-register?branchId={_data.BranchA.Id}"))!;
        Assert.Equal((mine.Id, 1500m, true), (register.Session!.Id, register.Session.ExpectedCash, register.Session.CanClose));
        var other = Assert.Single(register.OtherOpen);
        Assert.Equal((adminShift.Id, false), (other.Id, other.CanClose));

        var refused = await _reception.PostAsJsonAsync($"/api/cash-sessions/{adminShift.Id}/close", new CloseCashSessionRequest { CountedCash = 200m });
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal(FiscalErrorCodes.NotYourCashSession, await CodeAsync(refused));
        Assert.Equal(HttpStatusCode.OK,
            (await _admin.PostAsJsonAsync($"/api/cash-sessions/{mine.Id}/close", new CloseCashSessionRequest { CountedCash = 1500m })).StatusCode);

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, BranchZone));
        var day = (await _reception.GetFromJsonAsync<List<CashSessionDto>>($"/api/cash-sessions?branchId={_data.BranchA.Id}&date={today:yyyy-MM-dd}"))!;
        Assert.Equal([mine.Id, adminShift.Id], day.Select(s => s.Id));
        Assert.Equal(["Closed", "Open"], day.Select(s => s.Status));
    }

    [Fact]
    public async Task TheClosingReport_IsAPdf_WithInvoicesOfTheShift()
    {
        await FiscalSetupAsync();
        var session = await OpenAsync(0m);
        var request = Payment(6000m);
        request.Invoice = new InvoiceOptions { Type = FiscalReceiptTypeNames.Consumo };
        await _reception.PostAsJsonAsync("/api/payments", request);

        var invoices = (await _reception.GetFromJsonAsync<List<InvoiceDto>>($"/api/cash-sessions/{session.Id}/invoices"))!;
        var shift = (await _reception.GetFromJsonAsync<CashSessionDto>($"/api/cash-sessions/{session.Id}"))!;
        var report = await _reception.GetAsync($"/api/cash-sessions/{session.Id}/report");

        Assert.Equal("B0200000001", Assert.Single(invoices).Ncf);
        Assert.Equal((1, 6000m), (shift.InvoiceCount, shift.InvoiceTotal));
        Assert.Equal("application/pdf", report.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.Forbidden, (await _dentist.GetAsync($"/api/cash-sessions/{session.Id}/report")).StatusCode);
    }

    [Fact]
    public async Task AnotherClinic_SeesNoInvoiceRangeOrShift()
    {
        await FiscalSetupAsync();
        var session = await OpenAsync(0m);
        var payment = (await (await _reception.PostAsJsonAsync("/api/payments", Payment(100m))).Content.ReadFromJsonAsync<PaymentDto>())!;
        var invoice = (await (await IssueAsync(FiscalReceiptTypeNames.Consumo)).Content.ReadFromJsonAsync<InvoiceDto>())!;
        var range = Assert.Single((await _admin.GetFromJsonAsync<List<FiscalSequenceDto>>("/api/fiscal-sequences"))!, s => s.Type == FiscalReceiptTypeNames.Consumo);
        using var otherAdmin = await TestData.SignedInClientAsync(_factory, UserRole.Admin, "b");

        Assert.Empty((await otherAdmin.GetFromJsonAsync<List<FiscalSequenceDto>>("/api/fiscal-sequences"))!);
        Assert.All((await otherAdmin.GetFromJsonAsync<List<ReceiptTypeOptionDto>>("/api/invoices/receipt-types"))!, t => Assert.False(t.Available));
        Assert.Equal(HttpStatusCode.NotFound, (await otherAdmin.PostAsync($"/api/fiscal-sequences/{range.Id}/retire", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherAdmin.GetAsync($"/api/invoices/{invoice.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherAdmin.GetAsync($"/api/invoices/{invoice.Id}/pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherAdmin.PostAsJsonAsync($"/api/invoices/{invoice.Id}/void", new VoidRequest { Reason = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherAdmin.PostAsJsonAsync($"/api/payments/{payment.Id}/void", new VoidRequest { Reason = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherAdmin.GetAsync($"/api/cash-sessions/{session.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherAdmin.GetAsync($"/api/cash-sessions/{session.Id}/report")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherAdmin.GetAsync($"/api/cash-sessions/{session.Id}/invoices")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherAdmin.GetAsync($"/api/cash-sessions?branchId={_data.BranchA.Id}&date=2026-12-14")).StatusCode);
        var steal = new IssueInvoiceRequest { PatientId = _camila.Id, BranchId = _data.BranchB.Id, ChargeIds = [_charges[0].Id], Invoice = new InvoiceOptions() };
        Assert.Equal(HttpStatusCode.NotFound, (await otherAdmin.PostAsJsonAsync("/api/invoices", steal)).StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api/fiscal-sequences")]
    [InlineData("POST", "/api/fiscal-sequences")]
    [InlineData("POST", "/api/fiscal-sequences/00000000-0000-0000-0000-000000000001/retire")]
    [InlineData("GET", "/api/invoices/receipt-types")]
    [InlineData("POST", "/api/invoices")]
    [InlineData("GET", "/api/invoices/00000000-0000-0000-0000-000000000001")]
    [InlineData("GET", "/api/invoices/00000000-0000-0000-0000-000000000001/pdf")]
    [InlineData("POST", "/api/invoices/00000000-0000-0000-0000-000000000001/void")]
    [InlineData("POST", "/api/payments/00000000-0000-0000-0000-000000000001/void")]
    [InlineData("GET", "/api/cash-sessions?branchId=00000000-0000-0000-0000-000000000001&date=2026-12-14")]
    [InlineData("GET", "/api/cash-sessions/00000000-0000-0000-0000-000000000001/report")]
    [InlineData("GET", "/api/cash-sessions/00000000-0000-0000-0000-000000000001/invoices")]
    public async Task Anonymous_Is401(string method, string url)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), url) { Content = method == "GET" ? null : JsonContent.Create(new { }) };

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(request)).StatusCode);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();

    private AddFiscalSequenceRequest Range(string type, int from, int to, DateOnly? expiresOn = null)
        => new() { Type = type, From = from, To = to, ExpiresOn = expiresOn ?? NextYear };

    private Task<HttpResponseMessage> PostRangeAsync(string type, int from, int to, DateOnly? expiresOn = null)
        => _admin.PostAsJsonAsync("/api/fiscal-sequences", Range(type, from, to, expiresOn));

    private async Task<FiscalSequenceDto> AddRangeAsync(string type, int from, int to)
    {
        var response = await PostRangeAsync(type, from, to);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<FiscalSequenceDto>())!;
    }

    private async Task SetClinicRncAsync()
        => Assert.Equal(HttpStatusCode.OK, (await _admin.PutAsJsonAsync("/api/clinic", new UpdateClinicRequest { Name = _data.ClinicA.Name, TaxId = "130000001" })).StatusCode);

    /// <summary>The clinic's RNC plus a B02 and a B01 range.</summary>
    private async Task FiscalSetupAsync()
    {
        await SetClinicRncAsync();
        await AddRangeAsync(FiscalReceiptTypeNames.Consumo, 1, 100);
        await AddRangeAsync(FiscalReceiptTypeNames.CreditoFiscal, 1, 100);
    }

    private Task<HttpResponseMessage> IssueAsync(string type, string? taxId = null, List<Guid>? chargeIds = null)
        => _reception.PostAsJsonAsync("/api/invoices", new IssueInvoiceRequest
        {
            PatientId = _camila.Id,
            BranchId = _data.BranchA.Id,
            ChargeIds = chargeIds ?? [.. _charges.Select(c => c.Id)],
            Invoice = new InvoiceOptions { Type = type, CustomerTaxId = taxId },
        });

    private async Task<PatientAccountDto> AccountAsync()
        => (await _reception.GetFromJsonAsync<PatientAccountDto>($"/api/patients/{_camila.Id}/account"))!;

    private RecordPaymentRequest Payment(decimal amount, string method = PaymentMethods.Cash, string? reference = null) => new()
    {
        PatientId = _camila.Id,
        BranchId = _data.BranchA.Id,
        ChargeIds = [.. _charges.Select(c => c.Id)],
        Amount = amount,
        Method = method,
        Reference = reference,
    };

    private async Task<CashSessionDto> OpenAsync(decimal openingFloat, HttpClient? client = null)
    {
        var response = await (client ?? _reception).PostAsJsonAsync("/api/cash-sessions", new OpenCashSessionRequest { BranchId = _data.BranchA.Id, OpeningFloat = openingFloat });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CashSessionDto>())!;
    }

    private async Task<ProcedureDto> ProcedureAsync(string code, string name, decimal price)
        => (await (await _admin.PostAsJsonAsync("/api/procedures", new SaveProcedureRequest { Code = code, Name = name, Price = price }))
            .Content.ReadFromJsonAsync<ProcedureDto>())!;

    /// <summary>Books now in a fresh chair, checks in, starts treatment and closes the note.</summary>
    private async Task<AppointmentDto> VisitAsync(SaveClinicalNoteRequest note)
    {
        var chair = (await (await _admin.PostAsJsonAsync("/api/chairs", new SaveChairRequest { BranchId = _data.BranchA.Id, Name = "Sillón 10" }))
            .Content.ReadFromJsonAsync<ChairDto>())!;
        var dentistId = Assert.Single((await _reception.GetFromJsonAsync<List<DentistDto>>("/api/dentists"))!).Id;
        var now = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, BranchZone);
        var start = now.Date.AddMinutes(Math.Floor(now.TimeOfDay.TotalMinutes / 5) * 5);
        var booked = await _reception.PostAsJsonAsync("/api/appointments", new CreateAppointmentRequest
        {
            PatientId = _camila.Id,
            BranchId = _data.BranchA.Id,
            DentistId = dentistId,
            ChairId = chair.Id,
            Start = start,
            DurationMinutes = 5,
        });
        Assert.Equal(HttpStatusCode.Created, booked.StatusCode);
        var appointment = (await booked.Content.ReadFromJsonAsync<AppointmentDto>())!;
        await _reception.PostAsync($"/api/appointments/{appointment.Id}/check-in", null);
        await _dentist.PostAsync($"/api/appointments/{appointment.Id}/start-treatment", null);
        var url = $"/api/appointments/{appointment.Id}/clinical-note";
        Assert.Equal(HttpStatusCode.OK, (await _dentist.PutAsJsonAsync(url, note)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _dentist.PostAsJsonAsync($"{url}/close", new CloseClinicalNoteRequest { Version = 1 })).StatusCode);
        return appointment;
    }
}
