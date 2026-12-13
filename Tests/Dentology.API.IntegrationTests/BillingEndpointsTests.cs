using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dentology.Contracts.Dtos.Billing;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Domain.Identity;

namespace Dentology.API.IntegrationTests;

/// <summary>
/// Sprint 7 end to end: a closed note (resin 3,500 + cleaning 2,500) leaves RD$ 6,000 to pay; the receptionist
/// opens the cash register with RD$ 2,000, records payments and closes the shift.
/// </summary>
public sealed class BillingEndpointsTests : IAsyncLifetime, IDisposable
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
        _charges = (await _reception.GetFromJsonAsync<PatientAccountDto>($"/api/patients/{_camila.Id}/account"))!.Charges.ToList();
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
    public async Task ClosingTheNote_ChargesItsProcedures()
    {
        var account = (await _reception.GetFromJsonAsync<PatientAccountDto>($"/api/patients/{_camila.Id}/account"))!;

        Assert.Equal(6000m, account.Balance);
        Assert.Equal(["PRO-01", "RES-01"], account.Charges.Select(c => c.Code).Order(StringComparer.Ordinal));
        Assert.All(account.Charges, c => Assert.Equal(_appointment.Number, c.AppointmentNumber));
        var pending = Assert.Single((await _reception.GetFromJsonAsync<List<PendingAccountDto>>("/api/billing/pending"))!);
        Assert.Equal((_camila.Id, 6000m, 2), (pending.PatientId, pending.Balance, pending.ChargeCount));
    }

    [Fact]
    public async Task NoOpenCashSession_NoPayment()
    {
        var response = await _reception.PostAsJsonAsync("/api/payments", Payment(1000m));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(BillingErrorCodes.NoOpenCashSession, await CodeAsync(response));
    }

    [Fact]
    public async Task PartialThenFullPayment_UpdatesBalance_AndCompletesTheVisit()
    {
        await OpenAsync(2000m);

        var first = await _reception.PostAsJsonAsync("/api/payments", Payment(4000m));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var partial = (await first.Content.ReadFromJsonAsync<PaymentDto>())!;
        Assert.Equal(("RC-000001", 2000m, "Cash"), (partial.Number, partial.BalanceAfter, partial.Method));
        Assert.Equal(4000m, partial.Allocations.Sum(a => a.Amount));
        Assert.False(string.IsNullOrEmpty(partial.ReceivedBy));
        Assert.Equal("Completed", (await _reception.GetFromJsonAsync<AppointmentDto>($"/api/appointments/{_appointment.Id}"))!.Status);
        var history = (await _reception.GetFromJsonAsync<List<AppointmentHistoryDto>>($"/api/appointments/{_appointment.Id}/history"))!;
        Assert.Equal(["PendingPayment", "Completed"], history.TakeLast(2).Select(h => h.ToStatus));
        Assert.Equal(2000m, (await _reception.GetFromJsonAsync<PatientAccountDto>($"/api/patients/{_camila.Id}/account"))!.Balance);

        var rest = Payment(2000m, PaymentMethods.Card, "AUT-778812");
        rest.ChargeIds = await UnpaidAsync();
        var second = (await (await _reception.PostAsJsonAsync("/api/payments", rest)).Content.ReadFromJsonAsync<PaymentDto>())!;

        Assert.Equal(("RC-000002", 0m, "AUT-778812"), (second.Number, second.BalanceAfter, second.Reference));
        var account = (await _reception.GetFromJsonAsync<PatientAccountDto>($"/api/patients/{_camila.Id}/account"))!;
        Assert.Equal(0m, account.Balance);
        Assert.Equal(["RC-000002", "RC-000001"], account.Payments.Select(p => p.Number));
        Assert.Empty((await _reception.GetFromJsonAsync<List<PendingAccountDto>>("/api/billing/pending"))!);
    }

    [Fact]
    public async Task ASmallPartialPayment_KeepsThePatientInTheQueue()
    {
        // SQLite keeps decimals as text: "500" sorts after "3500", so the unpaid filter must compare numbers.
        await OpenAsync(0m);
        var small = Payment(500m);
        small.ChargeIds = [_charges.Single(c => c.Code == "RES-01").Id];
        await _reception.PostAsJsonAsync("/api/payments", small);

        var pending = Assert.Single((await _reception.GetFromJsonAsync<List<PendingAccountDto>>("/api/billing/pending"))!);

        Assert.Equal((5500m, 2), (pending.Balance, pending.ChargeCount));
    }

    [Fact]
    public async Task InvalidPayments_AreRefused()
    {
        await OpenAsync(0m);

        Assert.Equal(BillingErrorCodes.ReferenceRequired, await CodeAsync(await _reception.PostAsJsonAsync("/api/payments", Payment(100m, PaymentMethods.Card))));
        Assert.Equal(BillingErrorCodes.AmountExceedsBalance, await CodeAsync(await _reception.PostAsJsonAsync("/api/payments", Payment(6000.01m))));
        Assert.Equal(BillingErrorCodes.InvalidAmount, await CodeAsync(await _reception.PostAsJsonAsync("/api/payments", Payment(10.005m))));
        Assert.Equal(BillingErrorCodes.InvalidPaymentMethod, await CodeAsync(await _reception.PostAsJsonAsync("/api/payments", Payment(100m, "Crypto"))));
        var unknown = Payment(100m);
        unknown.ChargeIds = [Guid.NewGuid()];
        Assert.Equal(BillingErrorCodes.InvalidCharges, await CodeAsync(await _reception.PostAsJsonAsync("/api/payments", unknown)));

        await _reception.PostAsJsonAsync("/api/payments", Payment(6000m));
        Assert.Equal(BillingErrorCodes.InvalidCharges, await CodeAsync(await _reception.PostAsJsonAsync("/api/payments", Payment(1m))));
        Assert.Equal("Completed", (await _reception.GetFromJsonAsync<AppointmentDto>($"/api/appointments/{_appointment.Id}"))!.Status);
    }

    [Fact]
    public async Task Receipt_IsAPdf()
    {
        await OpenAsync(0m);
        var payment = (await (await _reception.PostAsJsonAsync("/api/payments", Payment(4000m))).Content.ReadFromJsonAsync<PaymentDto>())!;

        var response = await _reception.GetAsync($"/api/payments/{payment.Id}/receipt");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("recibo-RC-000001.pdf", response.Content.Headers.ContentDisposition?.FileNameStar ?? response.Content.Headers.ContentDisposition?.FileName);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
    }

    [Fact]
    public async Task Closing_MatchesThePayments()
    {
        var session = await OpenAsync(2000m);
        Assert.Equal(HttpStatusCode.Conflict, (await _reception.PostAsJsonAsync("/api/cash-sessions", new OpenCashSessionRequest { BranchId = _data.BranchA.Id })).StatusCode);
        await _reception.PostAsJsonAsync("/api/payments", Payment(4000m));
        var transfer = Payment(1500m, PaymentMethods.Transfer, "TRF-1");
        transfer.ChargeIds = await UnpaidAsync();
        Assert.Equal(HttpStatusCode.Created, (await _reception.PostAsJsonAsync("/api/payments", transfer)).StatusCode);

        var register = (await _reception.GetFromJsonAsync<CashRegisterDto>("/api/cash-register"))!;
        var open = register.Session!;
        Assert.Equal((2, 5500m, 4000m, 6000m), (open.PaymentCount, open.Total, open.CashPayments, open.ExpectedCash));
        Assert.Equal([("Cash", 1, 4000m), ("Card", 0, 0m), ("Transfer", 1, 1500m)], open.ByMethod.Select(m => (m.Method, m.Count, m.Amount)));
        Assert.Equal(2, (await _reception.GetFromJsonAsync<List<PaymentDto>>($"/api/cash-sessions/{session.Id}/payments"))!.Count);

        var short_ = await _reception.PostAsJsonAsync($"/api/cash-sessions/{session.Id}/close", new CloseCashSessionRequest { CountedCash = 5900m });
        Assert.Equal(BillingErrorCodes.ClosingNoteRequired, await CodeAsync(short_));

        var close = await _reception.PostAsJsonAsync($"/api/cash-sessions/{session.Id}/close", new CloseCashSessionRequest { CountedCash = 6000m });
        Assert.Equal(HttpStatusCode.OK, close.StatusCode);
        var closed = (await close.Content.ReadFromJsonAsync<CashSessionDto>())!;
        Assert.Equal(("Closed", 6000m, 0m), (closed.Status, closed.ExpectedCash, closed.Difference));

        Assert.Equal(BillingErrorCodes.NoOpenCashSession, await CodeAsync(await _reception.PostAsJsonAsync("/api/payments", Payment(100m))));
        Assert.Equal(BillingErrorCodes.CashSessionClosed,
            await CodeAsync(await _reception.PostAsJsonAsync($"/api/cash-sessions/{session.Id}/close", new CloseCashSessionRequest { CountedCash = 6000m })));
        var after = (await _reception.GetFromJsonAsync<CashRegisterDto>("/api/cash-register"))!;
        Assert.Null(after.Session);
        Assert.Equal(session.Id, after.LastClosed!.Id);
    }

    [Fact]
    public async Task NoChargeNote_CompletesTheVisit_WithNothingToPay()
    {
        var visit = await VisitAsync(new SaveClinicalNoteRequest { BaseVersion = 0, TreatmentDone = "Revisión de cortesía", NoCharge = true }, hour: 1);

        Assert.Equal("Completed", (await _reception.GetFromJsonAsync<AppointmentDto>($"/api/appointments/{visit.Id}"))!.Status);
        Assert.Equal(6000m, (await _reception.GetFromJsonAsync<PatientAccountDto>($"/api/patients/{_camila.Id}/account"))!.Balance);
    }

    [Theory]
    [InlineData(UserRole.Dentist)]
    [InlineData(UserRole.Assistant)]
    public async Task ClinicalRoles_DoNotHandleMoney(UserRole role)
    {
        using var client = await TestData.SignedInClientAsync(_factory, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/billing/pending")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/patients/{_camila.Id}/account")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/cash-register")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/cash-sessions", new OpenCashSessionRequest { BranchId = _data.BranchA.Id })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/payments", Payment(100m))).StatusCode);
    }

    [Fact]
    public async Task AdminHandlesMoneyToo()
    {
        var session = await OpenAsync(0m, _admin);

        Assert.Equal(HttpStatusCode.Created, (await _admin.PostAsJsonAsync("/api/payments", Payment(100m))).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await _admin.PostAsJsonAsync($"/api/cash-sessions/{session.Id}/close", new CloseCashSessionRequest { CountedCash = 100m })).StatusCode);
    }

    [Fact]
    public async Task AnotherClinic_SeesNothing()
    {
        var session = await OpenAsync(0m);
        var payment = (await (await _reception.PostAsJsonAsync("/api/payments", Payment(100m))).Content.ReadFromJsonAsync<PaymentDto>())!;
        using var other = await TestData.SignedInClientAsync(_factory, UserRole.Receptionist, "b");

        Assert.Empty((await other.GetFromJsonAsync<List<PendingAccountDto>>("/api/billing/pending"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/patients/{_camila.Id}/account")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/payments/{payment.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/payments/{payment.Id}/receipt")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/cash-sessions/{session.Id}/payments")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await other.PostAsJsonAsync($"/api/cash-sessions/{session.Id}/close", new CloseCashSessionRequest { CountedCash = 0 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/cash-register?branchId={_data.BranchA.Id}")).StatusCode);
        var theirs = new OpenCashSessionRequest { BranchId = _data.BranchB.Id };
        Assert.Equal(HttpStatusCode.Created, (await other.PostAsJsonAsync("/api/cash-sessions", theirs)).StatusCode);
        var steal = Payment(100m);
        steal.BranchId = _data.BranchB.Id;
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync("/api/payments", steal)).StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api/billing/pending")]
    [InlineData("GET", "/api/patients/00000000-0000-0000-0000-000000000001/account")]
    [InlineData("POST", "/api/payments")]
    [InlineData("GET", "/api/payments/00000000-0000-0000-0000-000000000001/receipt")]
    [InlineData("GET", "/api/cash-register")]
    [InlineData("POST", "/api/cash-sessions")]
    [InlineData("POST", "/api/cash-sessions/00000000-0000-0000-0000-000000000001/close")]
    public async Task Anonymous_Is401(string method, string url)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), url) { Content = method == "GET" ? null : JsonContent.Create(new { }) };

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(request)).StatusCode);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();

    private RecordPaymentRequest Payment(decimal amount, string method = PaymentMethods.Cash, string? reference = null) => new()
    {
        PatientId = _camila.Id,
        BranchId = _data.BranchA.Id,
        ChargeIds = [.. _charges.Select(c => c.Id)],
        Amount = amount,
        Method = method,
        Reference = reference,
    };

    private async Task<List<Guid>> UnpaidAsync()
        => [.. (await _reception.GetFromJsonAsync<PatientAccountDto>($"/api/patients/{_camila.Id}/account"))!.Charges.Where(c => c.Balance > 0).Select(c => c.Id)];

    private async Task<CashSessionDto> OpenAsync(decimal openingFloat, HttpClient? client = null)
    {
        var response = await (client ?? _reception).PostAsJsonAsync("/api/cash-sessions", new OpenCashSessionRequest { BranchId = _data.BranchA.Id, OpeningFloat = openingFloat });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CashSessionDto>())!;
    }

    private async Task<ProcedureDto> ProcedureAsync(string code, string name, decimal price)
        => (await (await _admin.PostAsJsonAsync("/api/procedures", new SaveProcedureRequest { Code = code, Name = name, Price = price }))
            .Content.ReadFromJsonAsync<ProcedureDto>())!;

    /// <summary>Books today in a fresh chair, checks in, starts treatment and closes the note.</summary>
    private async Task<AppointmentDto> VisitAsync(SaveClinicalNoteRequest note, int hour = 0)
    {
        var chair = (await (await _admin.PostAsJsonAsync("/api/chairs", new SaveChairRequest { BranchId = _data.BranchA.Id, Name = $"Sillón {hour + 10}" }))
            .Content.ReadFromJsonAsync<ChairDto>())!;
        var dentistId = Assert.Single((await _reception.GetFromJsonAsync<List<DentistDto>>("/api/dentists"))!).Id;
        var now = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, BranchZone);
        var slot = now.Date.AddMinutes(Math.Floor(now.TimeOfDay.TotalMinutes / 5) * 5);
        var start = slot.AddMinutes(hour * 10);
        if (start.AddMinutes(5) > now.Date.AddDays(1))
        {
            // Late at night the later slot is tomorrow: take the same distance earlier today instead.
            start = slot.AddMinutes(-hour * 10);
        }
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
