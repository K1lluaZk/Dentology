using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dentology.Contracts.Dtos.Billing;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Contracts.Dtos.Treatment;
using Dentology.Domain.Identity;

namespace Dentology.API.IntegrationTests;

/// <summary>
/// Sprint 13: the dentist marks approved plan items as done in the visit's clinical note; closing the note marks
/// them done and recalculates the plan's progress.
/// </summary>
public sealed class PlanProgressEndpointsTests : IAsyncLifetime, IDisposable
{
    private static readonly TimeZoneInfo BranchZone = TimeZoneInfo.FindSystemTimeZoneById("America/Santo_Domingo");

    private readonly DentologyApiFactory _factory = new();
    private TestData _data = null!;
    private HttpClient _admin = null!;
    private HttpClient _reception = null!;
    private HttpClient _dentist = null!;
    private PatientDto _camila = null!;
    private ProcedureDto _resin = null!;
    private ProcedureDto _rootCanal = null!;
    private ProcedureDto _cleaning = null!;
    private AppointmentDto _appointment = null!;
    private TreatmentPlanDto _plan = null!;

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
        _resin = await ProcedureAsync("RES-01", 1800m, ChargeUnits.PerSurface);
        _rootCanal = await ProcedureAsync("END-02", 14000m, ChargeUnits.PerTooth);
        _cleaning = await ProcedureAsync("PRO-01", 2500m, ChargeUnits.General);

        // Plan: root canal 46 and resin 16 MO approved; cleaning declined.
        var created = await _dentist.PostAsJsonAsync($"/api/patients/{_camila.Id}/treatment-plans", new SaveTreatmentPlanRequest
        {
            Title = "Rehabilitación",
            Phases =
            [
                new TreatmentPhaseRequest
                {
                    Items =
                    [
                        new TreatmentPlanItemRequest { ProcedureId = _rootCanal.Id, Tooth = 46 },
                        new TreatmentPlanItemRequest { ProcedureId = _resin.Id, Tooth = 16, Surfaces = "MO" },
                        new TreatmentPlanItemRequest { ProcedureId = _cleaning.Id },
                    ],
                },
            ],
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var draft = (await created.Content.ReadFromJsonAsync<TreatmentPlanDto>())!;
        _plan = await PostAsync<TreatmentPlanDto>(_reception, $"/api/treatment-plans/{draft.Id}/approve", new ApproveTreatmentPlanRequest
        {
            Version = draft.Version,
            ItemIds = [draft.Items[0].Id, draft.Items[1].Id],
        });

        var chair = (await (await _admin.PostAsJsonAsync("/api/chairs", new SaveChairRequest { BranchId = _data.BranchA.Id, Name = "Sillón 01" }))
            .Content.ReadFromJsonAsync<ChairDto>())!;
        var dentistId = Assert.Single((await _reception.GetFromJsonAsync<List<DentistDto>>("/api/dentists"))!).Id;
        _appointment = await PostAsync<AppointmentDto>(_reception, "/api/appointments", new CreateAppointmentRequest
        {
            PatientId = _camila.Id,
            BranchId = _data.BranchA.Id,
            DentistId = dentistId,
            ChairId = chair.Id,
            Start = LocalNowStep(),
            DurationMinutes = 5,
        });
        Assert.Equal(HttpStatusCode.OK, (await _reception.PostAsync($"/api/appointments/{_appointment.Id}/check-in", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _dentist.PostAsync($"/api/appointments/{_appointment.Id}/start-treatment", null)).StatusCode);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose()
    {
        _admin.Dispose();
        _reception.Dispose();
        _dentist.Dispose();
        _factory.Dispose();
    }

    private string NoteUrl => $"/api/appointments/{_appointment.Id}/clinical-note";

    private string ActiveUrl => $"/api/patients/{_camila.Id}/treatment-plans/active";

    [Fact]
    public async Task TheNote_OffersTheApprovedPlansWithWorkToDo()
    {
        var active = (await _dentist.GetFromJsonAsync<List<TreatmentPlanDto>>(ActiveUrl))!;

        var plan = Assert.Single(active);
        Assert.Equal((_plan.Id, 0, 2, 0), (plan.Id, plan.DoneCount, plan.AcceptedCount, plan.Progress));
        Assert.Equal(
            [PlanItemStatuses.Approved, PlanItemStatuses.Approved, PlanItemStatuses.Declined],
            plan.Items.Select(i => i.Status));
    }

    [Fact]
    public async Task ClosingTheNote_MarksTheItemsDone_RecalculatesProgress_AndChargesTheApprovedPrice()
    {
        await SetPriceAsync(_resin, 2200m);
        var saved = await SaveNoteAsync(0, _plan.Items[1].Id);
        var line = Assert.Single(saved.Procedures);
        Assert.Equal(("RES-01", 16, "MO", 2, 1800m, _plan.Items[1].Id, _plan.Number), (line.Code, line.Tooth, line.Surfaces, line.Quantity, line.UnitPrice, line.PlanItemId, line.PlanNumber));

        var before = await _dentist.GetFromJsonAsync<TreatmentPlanDto>($"/api/treatment-plans/{_plan.Id}");
        Assert.Equal(0, before!.Progress);

        await PostAsync<ClinicalNoteDto>(_dentist, $"{NoteUrl}/close", new CloseClinicalNoteRequest { Version = saved.Version });

        var plan = (await _reception.GetFromJsonAsync<TreatmentPlanDto>($"/api/treatment-plans/{_plan.Id}"))!;
        Assert.Equal((1, 2, 50, 3600m), (plan.DoneCount, plan.AcceptedCount, plan.Progress, plan.DoneTotal));
        Assert.Equal(TreatmentPlanStatuses.PartiallyApproved, plan.Status);
        var done = plan.Items[1];
        Assert.Equal((PlanItemStatuses.Done, _appointment.Id), (done.Status, done.DoneInAppointmentId));
        Assert.Equal(DateTimeKind.Utc, done.DoneAt!.Value.Kind);
        var summary = Assert.Single((await _reception.GetFromJsonAsync<List<TreatmentPlanSummaryDto>>($"/api/patients/{_camila.Id}/treatment-plans"))!);
        Assert.Equal((1, 2, 50), (summary.DoneCount, summary.AcceptedCount, summary.Progress));

        var charge = Assert.Single((await _reception.GetFromJsonAsync<PatientAccountDto>($"/api/patients/{_camila.Id}/account"))!.Charges);
        Assert.Equal(3600m, charge.Amount);

        var pending = Assert.Single((await _dentist.GetFromJsonAsync<List<TreatmentPlanDto>>(ActiveUrl))!);
        Assert.Equal([PlanItemStatuses.Approved, PlanItemStatuses.Done, PlanItemStatuses.Declined], pending.Items.Select(i => i.Status));
    }

    [Fact]
    public async Task DoingEveryApprovedItem_CompletesThePlan()
    {
        var saved = await SaveNoteAsync(0, _plan.Items[0].Id, _plan.Items[1].Id);

        await PostAsync<ClinicalNoteDto>(_dentist, $"{NoteUrl}/close", new CloseClinicalNoteRequest { Version = saved.Version });

        var plan = (await _dentist.GetFromJsonAsync<TreatmentPlanDto>($"/api/treatment-plans/{_plan.Id}"))!;
        Assert.Equal((TreatmentPlanStatuses.Completed, 100), (plan.Status, plan.Progress));
        Assert.NotNull(plan.CompletedAt);
        Assert.Empty((await _dentist.GetFromJsonAsync<List<TreatmentPlanDto>>(ActiveUrl))!);

        var quote = await _reception.GetAsync($"/api/treatment-plans/{_plan.Id}/quote");
        Assert.Equal(HttpStatusCode.OK, quote.StatusCode);
    }

    [Fact]
    public async Task OnlyPendingItemsOfThePatientsApprovedPlans_CanBeDone()
    {
        foreach (var itemId in new[] { _plan.Items[2].Id, Guid.NewGuid() })
        {
            var response = await _dentist.PutAsJsonAsync(NoteUrl, Draft(0, itemId));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(ClinicalErrorCodes.InvalidPlanItem, await CodeAsync(response));
        }

        var twice = await _dentist.PutAsJsonAsync(NoteUrl, Draft(0, _plan.Items[0].Id, _plan.Items[0].Id));
        Assert.Equal(ClinicalErrorCodes.InvalidPlanItem, await CodeAsync(twice));
    }

    [Fact]
    public async Task APlanCancelledBeforeClosing_BlocksTheClose_UntilTheLineIsRemoved()
    {
        var saved = await SaveNoteAsync(0, _plan.Items[0].Id);
        await PostAsync<TreatmentPlanDto>(_dentist, $"/api/treatment-plans/{_plan.Id}/cancel", new CancelTreatmentPlanRequest { Version = _plan.Version, Reason = "Cambió de diagnóstico" });

        var close = await _dentist.PostAsJsonAsync($"{NoteUrl}/close", new CloseClinicalNoteRequest { Version = saved.Version });

        Assert.Equal(HttpStatusCode.Conflict, close.StatusCode);
        Assert.Equal(ClinicalErrorCodes.PlanItemUnavailable, await CodeAsync(close));
        Assert.Equal("InTreatment", (await _reception.GetFromJsonAsync<AppointmentDto>($"/api/appointments/{_appointment.Id}"))!.Status);
    }

    [Theory]
    [InlineData(UserRole.Admin, HttpStatusCode.OK)]
    [InlineData(UserRole.Dentist, HttpStatusCode.OK)]
    [InlineData(UserRole.Assistant, HttpStatusCode.OK)]
    [InlineData(UserRole.Receptionist, HttpStatusCode.OK)]
    public async Task EveryRoleReadsTheActivePlans(UserRole role, HttpStatusCode expected)
    {
        using var client = await TestData.SignedInClientAsync(_factory, role);

        Assert.Equal(expected, (await client.GetAsync(ActiveUrl)).StatusCode);
    }

    [Fact]
    public async Task AnotherClinic_DoesNotSeeTheActivePlans_AndAnonymousIs401()
    {
        using var other = await TestData.SignedInClientAsync(_factory, UserRole.Dentist, "b");
        using var anonymous = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(ActiveUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(ActiveUrl)).StatusCode);
    }

    private static SaveClinicalNoteRequest Draft(int baseVersion, params Guid[] planItemIds) => new()
    {
        BaseVersion = baseVersion,
        Reason = "Control del plan",
        TreatmentDone = "Procedimientos del plan",
        Procedures = [.. planItemIds.Select(id => new NoteProcedureRequest { PlanItemId = id })],
    };

    private async Task<ClinicalNoteDto> SaveNoteAsync(int baseVersion, params Guid[] planItemIds)
    {
        var response = await _dentist.PutAsJsonAsync(NoteUrl, Draft(baseVersion, planItemIds));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ClinicalNoteDto>())!;
    }

    private static async Task<T> PostAsync<T>(HttpClient client, string url, object request)
    {
        var response = await client.PostAsJsonAsync(url, request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private async Task<ProcedureDto> ProcedureAsync(string code, decimal price, string unit)
    {
        var response = await _admin.PostAsJsonAsync("/api/procedures", new SaveProcedureRequest { Code = code, Name = code, Price = price, ChargeUnit = unit });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ProcedureDto>())!;
    }

    private async Task SetPriceAsync(ProcedureDto procedure, decimal price)
        => (await _admin.PutAsJsonAsync($"/api/procedures/{procedure.Id}", new SaveProcedureRequest
        {
            Code = procedure.Code,
            Name = procedure.Name,
            Price = price,
            ChargeUnit = procedure.ChargeUnit,
            Category = procedure.Category,
        })).EnsureSuccessStatusCode();

    private static DateTime LocalNowStep()
    {
        var now = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, BranchZone);
        return now.Date.AddMinutes(Math.Floor(now.TimeOfDay.TotalMinutes / 5) * 5);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();
}
