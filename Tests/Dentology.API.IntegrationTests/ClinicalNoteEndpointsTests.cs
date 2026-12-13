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
/// Sprint 6 end to end: procedure catalog (Admin), clinical note draft → close → PendingPayment, addenda,
/// and who may read or write it. "Today" appointments start at the current 5-minute step (see the lifecycle tests).
/// </summary>
public sealed class ClinicalNoteEndpointsTests : IAsyncLifetime, IDisposable
{
    private static readonly TimeZoneInfo BranchZone = TimeZoneInfo.FindSystemTimeZoneById("America/Santo_Domingo");
    private readonly DentologyApiFactory _factory = new();
    private TestData _data = null!;
    private HttpClient _admin = null!;
    private HttpClient _reception = null!;
    private HttpClient _dentist = null!;
    private HttpClient _assistant = null!;
    private PatientDto _camila = null!;
    private ProcedureDto _resin = null!;
    private AppointmentDto _appointment = null!;

    public async Task InitializeAsync()
    {
        _data = await TestData.SeedAsync(_factory);
        _admin = await TestData.SignedInClientAsync(_factory, UserRole.Admin);
        _reception = await TestData.SignedInClientAsync(_factory, UserRole.Receptionist);
        _dentist = await TestData.SignedInClientAsync(_factory, UserRole.Dentist);
        _assistant = await TestData.SignedInClientAsync(_factory, UserRole.Assistant);
        _camila = (await (await _reception.PostAsJsonAsync("/api/patients", new SavePatientRequest
        {
            FirstName = "Camila",
            LastName = "Vargas",
            Phone = "809-555-0118",
        })).Content.ReadFromJsonAsync<PatientDto>())!;
        var chair = (await (await _admin.PostAsJsonAsync("/api/chairs", new SaveChairRequest { BranchId = _data.BranchA.Id, Name = "Sillón 01" }))
            .Content.ReadFromJsonAsync<ChairDto>())!;
        _resin = await CreateProcedureAsync("res-01", "Restauración con resina", 3500m);
        var dentistId = Assert.Single((await _reception.GetFromJsonAsync<List<DentistDto>>("/api/dentists"))!).Id;

        var booked = await _reception.PostAsJsonAsync("/api/appointments", new CreateAppointmentRequest
        {
            PatientId = _camila.Id,
            BranchId = _data.BranchA.Id,
            DentistId = dentistId,
            ChairId = chair.Id,
            Start = LocalNowStep(),
            DurationMinutes = 5,
        });
        _appointment = (await booked.Content.ReadFromJsonAsync<AppointmentDto>())!;
        Assert.Equal(HttpStatusCode.OK, (await _reception.PostAsync($"/api/appointments/{_appointment.Id}/check-in", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _dentist.PostAsync($"/api/appointments/{_appointment.Id}/start-treatment", null)).StatusCode);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose()
    {
        _admin.Dispose();
        _reception.Dispose();
        _dentist.Dispose();
        _assistant.Dispose();
        _factory.Dispose();
    }

    private string NoteUrl => $"/api/appointments/{_appointment.Id}/clinical-note";

    [Fact]
    public async Task Catalog_EveryoneReads_OnlyAdminWrites()
    {
        var list = (await _reception.GetFromJsonAsync<List<ProcedureDto>>("/api/procedures"))!;
        Assert.Equal("RES-01", Assert.Single(list).Code);

        var byDentist = await _dentist.PostAsJsonAsync("/api/procedures", new SaveProcedureRequest { Code = "X", Name = "X", Price = 1 });
        var duplicate = await _admin.PostAsJsonAsync("/api/procedures", new SaveProcedureRequest { Code = "RES-01", Name = "Otra", Price = 1 });

        Assert.Equal(HttpStatusCode.Forbidden, byDentist.StatusCode);
        Assert.Equal(ClinicalErrorCodes.ProcedureCodeTaken, await CodeAsync(duplicate));
    }

    [Fact]
    public async Task Catalog_InactiveProcedures_OnlyOnRequest()
    {
        var update = await _admin.PutAsJsonAsync($"/api/procedures/{_resin.Id}", new SaveProcedureRequest
        {
            Code = _resin.Code,
            Name = _resin.Name,
            Price = 3800,
            IsActive = false,
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        Assert.Empty((await _reception.GetFromJsonAsync<List<ProcedureDto>>("/api/procedures"))!);
        Assert.Equal(3800m, Assert.Single((await _reception.GetFromJsonAsync<List<ProcedureDto>>("/api/procedures?includeInactive=true"))!).Price);
    }

    [Fact]
    public async Task FullVisit_DraftThenClose_GoesToPendingPayment()
    {
        var empty = (await _dentist.GetFromJsonAsync<ClinicalNoteDto>(NoteUrl))!;
        Assert.Null(empty.Id);
        Assert.Equal(0, empty.Version);

        var first = await SaveAsync(Draft(0, (_resin.Id, 46, 1)));
        Assert.Equal(1, first.Version);
        var second = await SaveAsync(Draft(1, (_resin.Id, 36, 2)));
        Assert.Equal(7000m, second.Total);
        Assert.Equal(36, Assert.Single(second.Procedures).Tooth);

        var closed = await _dentist.PostAsJsonAsync($"{NoteUrl}/close", new CloseClinicalNoteRequest { Version = 2 });
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        var note = (await closed.Content.ReadFromJsonAsync<ClinicalNoteDto>())!;
        Assert.Equal("Closed", note.Status);
        Assert.NotNull(note.ClosedAt);

        var appointment = (await _reception.GetFromJsonAsync<AppointmentDto>($"/api/appointments/{_appointment.Id}"))!;
        Assert.Equal("PendingPayment", appointment.Status);
        var history = (await _reception.GetFromJsonAsync<List<AppointmentHistoryDto>>($"/api/appointments/{_appointment.Id}/history"))!;
        Assert.Equal("PendingPayment", history[^1].ToStatus);

        var reread = (await _assistant.GetFromJsonAsync<ClinicalNoteDto>(NoteUrl))!;
        Assert.Equal(36, Assert.Single(reread.Procedures).Tooth);
        Assert.Equal("Resina en 46", reread.TreatmentDone);
    }

    [Fact]
    public async Task APriceChangeAfterSaving_DoesNotChangeTheNote()
    {
        await SaveAsync(Draft(0, (_resin.Id, 46, 1)));
        await _admin.PutAsJsonAsync($"/api/procedures/{_resin.Id}", new SaveProcedureRequest { Code = "RES-01", Name = "Resina", Price = 9999 });

        var note = (await _dentist.GetFromJsonAsync<ClinicalNoteDto>(NoteUrl))!;

        Assert.Equal(3500m, note.Total);
    }

    [Fact]
    public async Task Catalog_KeepsCategoryUnitAndBranchPrices_OfTheClinicsOwnBranches()
    {
        var request = new SaveProcedureRequest
        {
            Code = "RES-02",
            Name = "Resina por superficie",
            Category = ProcedureCategories.Restorative,
            ChargeUnit = ChargeUnits.PerSurface,
            Price = 1800,
            BranchPrices = [new ProcedureBranchPriceRequest { BranchId = _data.BranchB.Id, Price = 2000 }],
        };

        var otherClinicsBranch = await _admin.PostAsJsonAsync("/api/procedures", request);
        request.Category = "Magic";
        var unknownCategory = await _admin.PostAsJsonAsync("/api/procedures", request);
        request.Category = ProcedureCategories.Restorative;
        request.BranchPrices = [new ProcedureBranchPriceRequest { BranchId = _data.BranchA.Id, Price = 2000 }];
        var created = await _admin.PostAsJsonAsync("/api/procedures", request);

        Assert.Equal(ClinicalErrorCodes.InvalidBranchPrice, await CodeAsync(otherClinicsBranch));
        Assert.Equal(ClinicalErrorCodes.InvalidCategory, await CodeAsync(unknownCategory));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var read = (await _dentist.GetFromJsonAsync<List<ProcedureDto>>("/api/procedures"))!.Single(p => p.Code == "RES-02");
        Assert.Equal((ProcedureCategories.Restorative, ChargeUnits.PerSurface, 1800m), (read.Category, read.ChargeUnit, read.Price));
        Assert.Equal(2000m, read.PriceAt(_data.BranchA.Id));
        Assert.Equal(ProcedureCategories.Other, (await _reception.GetFromJsonAsync<List<ProcedureDto>>("/api/procedures"))!.Single(p => p.Code == "RES-01").Category);
    }

    [Fact]
    public async Task PerSurfaceVisit_ChargesTheBranchPrice_AndLaterPriceChangesDoNotReachIt()
    {
        var filling = await SaveProcedureAsync(null, new SaveProcedureRequest
        {
            Code = "RES-02",
            Name = "Resina por superficie",
            Category = ProcedureCategories.Restorative,
            ChargeUnit = ChargeUnits.PerSurface,
            Price = 1800,
            BranchPrices = [new ProcedureBranchPriceRequest { BranchId = _data.BranchA.Id, Price = 2000 }],
        });
        var request = Draft(0);
        request.Procedures = [new NoteProcedureRequest { ProcedureId = filling.Id, Tooth = 46, Surfaces = "OM" }];

        var noTooth = await _dentist.PutAsJsonAsync(NoteUrl, new SaveClinicalNoteRequest
        {
            Procedures = [new NoteProcedureRequest { ProcedureId = filling.Id, Surfaces = "O" }],
        });
        var saved = await SaveAsync(request);
        Assert.Equal(HttpStatusCode.OK, (await _dentist.PostAsJsonAsync($"{NoteUrl}/close", new CloseClinicalNoteRequest { Version = 1 })).StatusCode);
        await SaveProcedureAsync(filling.Id, new SaveProcedureRequest
        {
            Code = "RES-02",
            Name = "Resina",
            Category = ProcedureCategories.Restorative,
            ChargeUnit = ChargeUnits.PerSurface,
            Price = 2500,
            BranchPrices = [new ProcedureBranchPriceRequest { BranchId = _data.BranchA.Id, Price = 2800 }],
        });

        Assert.Equal(ClinicalErrorCodes.ToothRequired, await CodeAsync(noTooth));
        var line = Assert.Single(saved.Procedures);
        Assert.Equal(("MO", 2, 2000m, 4000m), (line.Surfaces, line.Quantity, line.UnitPrice, line.Amount));
        var charge = Assert.Single((await _reception.GetFromJsonAsync<PatientAccountDto>($"/api/patients/{_camila.Id}/account"))!.Charges);
        Assert.Equal(("Resina por superficie", 46, "MO", 4000m), (charge.Name, charge.Tooth, charge.Surfaces, charge.Amount));
        Assert.Equal(4000m, (await _dentist.GetFromJsonAsync<ClinicalNoteDto>(NoteUrl))!.Total);
    }

    [Fact]
    public async Task Close_WithoutProceduresOrNoCharge_Is400_AndStaysInTreatment()
    {
        await SaveAsync(Draft(0));

        var response = await _dentist.PostAsJsonAsync($"{NoteUrl}/close", new CloseClinicalNoteRequest { Version = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ClinicalErrorCodes.ProceduresRequired, await CodeAsync(response));
        Assert.Equal("InTreatment", (await _reception.GetFromJsonAsync<AppointmentDto>($"/api/appointments/{_appointment.Id}"))!.Status);
    }

    [Fact]
    public async Task NoCharge_ClosesWithoutProcedures()
    {
        var draft = Draft(0);
        draft.NoCharge = true;
        await SaveAsync(draft);

        var response = await _dentist.PostAsJsonAsync($"{NoteUrl}/close", new CloseClinicalNoteRequest { Version = 1 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<ClinicalNoteDto>())!.NoCharge);
    }

    [Fact]
    public async Task SavingAnOldVersion_Is409()
    {
        await SaveAsync(Draft(0));

        var stale = await _dentist.PutAsJsonAsync(NoteUrl, Draft(0));

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(ClinicalErrorCodes.NoteOutdated, await CodeAsync(stale));
    }

    [Fact]
    public async Task AfterClosing_CorrectionsAreOnlyAddenda()
    {
        await SaveAsync(Draft(0, (_resin.Id, 46, 1)));
        await _dentist.PostAsJsonAsync($"{NoteUrl}/close", new CloseClinicalNoteRequest { Version = 1 });

        var edit = await _dentist.PutAsJsonAsync(NoteUrl, Draft(2));
        var addendum = await _dentist.PostAsJsonAsync($"{NoteUrl}/addenda", new AddAddendumRequest { Text = "La pieza era la 47." });

        Assert.Equal(ClinicalErrorCodes.NoteClosed, await CodeAsync(edit));
        Assert.Equal(HttpStatusCode.OK, addendum.StatusCode);
        var note = (await addendum.Content.ReadFromJsonAsync<ClinicalNoteDto>())!;
        var added = Assert.Single(note.Addenda);
        Assert.Equal("La pieza era la 47.", added.Text);
        Assert.False(string.IsNullOrEmpty(added.AddedBy));
        Assert.Equal("Resina en 46", note.TreatmentDone);
    }

    [Fact]
    public async Task Addendum_OnADraft_Is409()
    {
        await SaveAsync(Draft(0));

        var response = await _dentist.PostAsJsonAsync($"{NoteUrl}/addenda", new AddAddendumRequest { Text = "x" });

        Assert.Equal(ClinicalErrorCodes.NoteNotClosed, await CodeAsync(response));
    }

    [Fact]
    public async Task InvalidToothOrProcedure_Is400()
    {
        var tooth = await _dentist.PutAsJsonAsync(NoteUrl, Draft(0, (_resin.Id, 19, 1)));
        var procedure = await _dentist.PutAsJsonAsync(NoteUrl, Draft(0, (Guid.NewGuid(), null, 1)));

        Assert.Equal(ClinicalErrorCodes.InvalidTooth, await CodeAsync(tooth));
        Assert.Equal(ClinicalErrorCodes.InvalidProcedure, await CodeAsync(procedure));
    }

    [Theory]
    [InlineData(UserRole.Receptionist, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden)]
    [InlineData(UserRole.Assistant, HttpStatusCode.OK, HttpStatusCode.Forbidden)]
    public async Task OnlyClinicalRolesRead_OnlyTheDentistWrites(UserRole role, HttpStatusCode read, HttpStatusCode write)
    {
        using var client = await TestData.SignedInClientAsync(_factory, role);

        Assert.Equal(read, (await client.GetAsync(NoteUrl)).StatusCode);
        Assert.Equal(read, (await client.GetAsync($"/api/patients/{_camila.Id}/clinical-notes")).StatusCode);
        Assert.Equal(write, (await client.PutAsJsonAsync(NoteUrl, Draft(0))).StatusCode);
        Assert.Equal(write, (await client.PostAsJsonAsync($"{NoteUrl}/close", new CloseClinicalNoteRequest { Version = 1 })).StatusCode);
    }

    [Fact]
    public async Task Admin_HoldsEveryPermission_ReadsAndWritesTheNote()
    {
        using var admin = await TestData.SignedInClientAsync(_factory, UserRole.Admin);

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(NoteUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync(NoteUrl, Draft(0))).StatusCode);
    }

    [Fact]
    public async Task AnotherDentist_CannotWriteThisNote_Is403()
    {
        await _admin.PostAsJsonAsync("/api/users", new Contracts.Dtos.Users.CreateUserRequest
        {
            Email = "ana@clinica-a.do",
            FullName = "Dra. Ana Gómez",
            Role = "Dentist",
            Password = "Clave1234",
        });
        using var ana = _factory.CreateClient();
        var login = await ana.PostAsJsonAsync("/api/auth/login", new Contracts.Dtos.Auth.LoginRequest { Email = "ana@clinica-a.do", Password = "Clave1234" });
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString();
        ana.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var response = await ana.PutAsJsonAsync(NoteUrl, Draft(0));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(SchedulingErrorCodes.NotYourAppointment, await CodeAsync(response));
    }

    [Fact]
    public async Task AnotherClinic_Gets404()
    {
        await SaveAsync(Draft(0));
        using var other = await TestData.SignedInClientAsync(_factory, UserRole.Dentist, "b");

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(NoteUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync(NoteUrl, Draft(1))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/patients/{_camila.Id}/clinical-notes")).StatusCode);
        Assert.Empty((await other.GetFromJsonAsync<List<ProcedureDto>>("/api/procedures"))!);
        using var otherAdmin = await TestData.SignedInClientAsync(_factory, UserRole.Admin, "b");
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await otherAdmin.PutAsJsonAsync($"/api/procedures/{_resin.Id}", new SaveProcedureRequest { Code = "X", Name = "X" })).StatusCode);
    }

    [Fact]
    public async Task PatientEvolution_ListsTheNotes()
    {
        await SaveAsync(Draft(0, (_resin.Id, 46, 1)));

        var notes = (await _dentist.GetFromJsonAsync<List<ClinicalNoteDto>>($"/api/patients/{_camila.Id}/clinical-notes"))!;

        var note = Assert.Single(notes);
        Assert.Equal(_appointment.Number, note.AppointmentNumber);
        Assert.Equal("Draft", note.Status);
    }

    [Theory]
    [InlineData("GET", "/api/procedures")]
    [InlineData("GET", "/api/appointments/00000000-0000-0000-0000-000000000001/clinical-note")]
    [InlineData("PUT", "/api/appointments/00000000-0000-0000-0000-000000000001/clinical-note")]
    [InlineData("POST", "/api/appointments/00000000-0000-0000-0000-000000000001/clinical-note/close")]
    [InlineData("GET", "/api/patients/00000000-0000-0000-0000-000000000001/clinical-notes")]
    public async Task Anonymous_Is401(string method, string url)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), url) { Content = method == "GET" ? null : JsonContent.Create(new { }) };

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(request)).StatusCode);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();

    private static DateTime LocalNowStep()
    {
        var now = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, BranchZone);
        return now.Date.AddMinutes(Math.Floor(now.TimeOfDay.TotalMinutes / 5) * 5);
    }

    private static SaveClinicalNoteRequest Draft(int baseVersion, params (Guid ProcedureId, int? Tooth, int Quantity)[] lines) => new()
    {
        BaseVersion = baseVersion,
        Reason = "Molestia al masticar",
        Findings = "Caries oclusal",
        TreatmentDone = "Resina en 46",
        Procedures = [.. lines.Select(l => new NoteProcedureRequest { ProcedureId = l.ProcedureId, Tooth = l.Tooth, Quantity = l.Quantity })],
    };

    private async Task<ClinicalNoteDto> SaveAsync(SaveClinicalNoteRequest request)
    {
        var response = await _dentist.PutAsJsonAsync(NoteUrl, request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ClinicalNoteDto>())!;
    }

    private async Task<ProcedureDto> SaveProcedureAsync(Guid? id, SaveProcedureRequest request)
    {
        var response = id is { } existing
            ? await _admin.PutAsJsonAsync($"/api/procedures/{existing}", request)
            : await _admin.PostAsJsonAsync("/api/procedures", request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ProcedureDto>())!;
    }

    private async Task<ProcedureDto> CreateProcedureAsync(string code, string name, decimal price)
    {
        var response = await _admin.PostAsJsonAsync("/api/procedures", new SaveProcedureRequest { Code = code, Name = name, Price = price });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProcedureDto>())!;
    }
}
