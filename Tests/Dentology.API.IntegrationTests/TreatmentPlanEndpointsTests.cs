using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Contracts.Dtos.Treatment;
using Dentology.Domain.Identity;

namespace Dentology.API.IntegrationTests;

/// <summary>Sprint 12: plans are written by dentists, presented by the front desk and frozen once decided.</summary>
public sealed class TreatmentPlanEndpointsTests : IAsyncLifetime, IDisposable
{
    private readonly DentologyApiFactory _factory = new();
    private TestData _data = null!;
    private HttpClient _admin = null!;
    private HttpClient _reception = null!;
    private HttpClient _dentist = null!;
    private HttpClient _assistant = null!;
    private PatientDto _camila = null!;
    private ProcedureDto _resin = null!;
    private ProcedureDto _rootCanal = null!;
    private ProcedureDto _cleaning = null!;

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
        _resin = await ProcedureAsync("RES-01", 1800m, ChargeUnits.PerSurface, ToothConditionNames.Caries, ToothConditionNames.Filling);
        _rootCanal = await ProcedureAsync("END-02", 14000m, ChargeUnits.PerTooth, ToothConditionNames.RootCanal);
        _cleaning = await ProcedureAsync("PRO-01", 2500m, ChargeUnits.General);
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

    private string ListUrl => $"/api/patients/{_camila.Id}/treatment-plans";

    [Fact]
    public async Task Catalog_KeepsWhichFindingsAProcedureTreats()
    {
        Assert.Equal([ToothConditionNames.Caries, ToothConditionNames.Filling], _resin.SuggestedFor);
        var listed = (await _dentist.GetFromJsonAsync<List<ProcedureDto>>("/api/procedures"))!.Single(p => p.Id == _resin.Id);
        Assert.Equal(_resin.SuggestedFor, listed.SuggestedFor);

        var bad = await _admin.PostAsJsonAsync("/api/procedures", new SaveProcedureRequest { Code = "X-1", Name = "X", Price = 1, SuggestedFor = ["Gingivitis"] });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal(OdontogramErrorCodes.InvalidCondition, await CodeAsync(bad));
    }

    [Fact]
    public async Task Dentist_CreatesAPricedPlanInPhases()
    {
        var plan = await CreateAsync();

        Assert.Equal(("PT-00001", TreatmentPlanStatuses.Draft, 1), (plan.Number, plan.Status, plan.Version));
        Assert.Equal(("Dentist a", "Sede A", _data.BranchA.Id), (plan.DentistName, plan.BranchName, plan.BranchId));
        Assert.Equal([new TreatmentPhaseDto(1, "Urgencia"), new TreatmentPhaseDto(2, null)], plan.Phases);
        Assert.Equal(["END-02", "RES-01", "PRO-01"], plan.Items.Select(i => i.Code));
        var resin = plan.Items[1];
        Assert.Equal((2, 16, "MOD", 3, 1800m, 5400m, "Retocar"), (resin.Phase, resin.Tooth, resin.Surfaces, resin.Quantity, resin.UnitPrice, resin.Amount, resin.Note));
        Assert.Equal(14000m + 5400m + 2500m, plan.Total);
        Assert.All(plan.Items, i => Assert.Equal(PlanItemStatuses.Proposed, i.Status));
        Assert.Equal(DateTimeKind.Utc, plan.CreatedAt.Kind);

        var list = (await _reception.GetFromJsonAsync<List<TreatmentPlanSummaryDto>>(ListUrl))!;
        var summary = Assert.Single(list);
        Assert.Equal((plan.Id, 3, plan.Total, 0m), (summary.Id, summary.Items, summary.Total, summary.ApprovedTotal));
    }

    [Fact]
    public async Task SavingTheDraft_ReplacesItsContent_AndRepricesIt()
    {
        var plan = await CreateAsync();
        await SetPriceAsync(_rootCanal, 15000m);

        var saved = await SaveAsync(plan.Id, Request(plan.Version, Phase("Única", Item(_rootCanal, 46))));

        Assert.Equal(2, saved.Version);
        var item = Assert.Single(saved.Items);
        Assert.Equal((1, 15000m), (item.Phase, item.UnitPrice));
        Assert.Equal([new TreatmentPhaseDto(1, "Única")], saved.Phases);
    }

    [Fact]
    public async Task AStaleScreen_IsAConflict()
    {
        var plan = await CreateAsync();
        await SaveAsync(plan.Id, Request(plan.Version, Phase(null, Item(_cleaning))));

        var response = await _dentist.PutAsJsonAsync($"/api/treatment-plans/{plan.Id}", Request(plan.Version, Phase(null)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(TreatmentPlanErrorCodes.Outdated, await CodeAsync(response));
    }

    [Theory]
    [InlineData("tooth", ClinicalErrorCodes.ToothRequired)]
    [InlineData("surfaces", ClinicalErrorCodes.SurfacesRequired)]
    [InlineData("fdi", ClinicalErrorCodes.InvalidTooth)]
    [InlineData("procedure", ClinicalErrorCodes.InvalidProcedure)]
    [InlineData("phases", TreatmentPlanErrorCodes.InvalidPhases)]
    [InlineData("branch", TreatmentPlanErrorCodes.InvalidBranch)]
    public async Task ItemsFollowTheCatalogRules(string problem, string code)
    {
        var request = problem switch
        {
            "tooth" => Request(0, Phase(null, Item(_rootCanal))),
            "surfaces" => Request(0, Phase(null, Item(_resin, 16))),
            "fdi" => Request(0, Phase(null, Item(_rootCanal, 19))),
            "procedure" => Request(0, Phase(null, new TreatmentPlanItemRequest { ProcedureId = Guid.NewGuid() })),
            "phases" => Request(0, Phase(null, [.. Enumerable.Range(0, 51).Select(_ => Item(_cleaning))]), Phase(null, [.. Enumerable.Range(0, 51).Select(_ => Item(_cleaning))])),
            _ => new SaveTreatmentPlanRequest { BranchId = _data.BranchB.Id, Phases = [Phase(null)] },
        };

        var response = await _dentist.PostAsJsonAsync(ListUrl, request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, await CodeAsync(response));
    }

    [Fact]
    public async Task ElevenPhases_AreRefusedByValidation()
    {
        var response = await _dentist.PostAsJsonAsync(ListUrl, new SaveTreatmentPlanRequest { Phases = [.. Enumerable.Range(0, 11).Select(_ => Phase(null))] });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Receptionist_RecordsAFullApproval()
    {
        var plan = await CreateAsync();

        var approved = await DecideAsync(_reception, plan, "approve", new ApproveTreatmentPlanRequest
        {
            Version = plan.Version,
            ItemIds = [.. plan.Items.Select(i => i.Id)],
            Note = "Firmó el presupuesto",
        });

        Assert.Equal(TreatmentPlanStatuses.Approved, approved.Status);
        Assert.Equal((approved.Total, "Receptionist a", "Firmó el presupuesto"), (approved.ApprovedTotal, approved.DecidedBy, approved.DecisionNote));
        Assert.All(approved.Items, i => Assert.Equal(PlanItemStatuses.Approved, i.Status));
        Assert.Equal(DateTimeKind.Utc, approved.DecidedAt!.Value.Kind);
    }

    [Fact]
    public async Task PartialApproval_DeclinesTheRest()
    {
        var plan = await CreateAsync();

        var approved = await DecideAsync(_dentist, plan, "approve", new ApproveTreatmentPlanRequest { Version = plan.Version, ItemIds = [plan.Items[0].Id] });

        Assert.Equal(TreatmentPlanStatuses.PartiallyApproved, approved.Status);
        Assert.Equal(14000m, approved.ApprovedTotal);
        Assert.Equal([PlanItemStatuses.Approved, PlanItemStatuses.Declined, PlanItemStatuses.Declined], approved.Items.Select(i => i.Status));
    }

    [Fact]
    public async Task PriceChanges_DoNotAlterAnApprovedPlan()
    {
        var plan = await CreateAsync();
        await DecideAsync(_reception, plan, "approve", new ApproveTreatmentPlanRequest { Version = plan.Version, ItemIds = [.. plan.Items.Select(i => i.Id)] });

        await SetPriceAsync(_rootCanal, 20000m);
        await SetPriceAsync(_resin, 2500m);

        var after = (await _assistant.GetFromJsonAsync<TreatmentPlanDto>($"/api/treatment-plans/{plan.Id}"))!;
        Assert.Equal([14000m, 1800m, 2500m], after.Items.Select(i => i.UnitPrice));
        Assert.Equal(plan.Total, after.ApprovedTotal);
    }

    [Fact]
    public async Task ADecidedPlan_DoesNotChange()
    {
        var plan = await CreateAsync();
        var rejected = await DecideAsync(_admin, plan, "reject", new RejectTreatmentPlanRequest { Version = plan.Version, Note = "Lo pensará" });
        Assert.Equal(TreatmentPlanStatuses.Rejected, rejected.Status);

        var edit = await _dentist.PutAsJsonAsync($"/api/treatment-plans/{plan.Id}", Request(rejected.Version, Phase(null)));
        var approve = await _reception.PostAsJsonAsync($"/api/treatment-plans/{plan.Id}/approve", new ApproveTreatmentPlanRequest { Version = rejected.Version, ItemIds = [plan.Items[0].Id] });
        var cancel = await _dentist.PostAsJsonAsync($"/api/treatment-plans/{plan.Id}/cancel", new CancelTreatmentPlanRequest { Version = rejected.Version, Reason = "x" });

        Assert.All([edit, approve, cancel], r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Equal(TreatmentPlanErrorCodes.Closed, await CodeAsync(edit));
    }

    [Fact]
    public async Task AnApprovedPlan_IsNotEdited_ButCanBeCancelled()
    {
        var plan = await CreateAsync();
        var approved = await DecideAsync(_reception, plan, "approve", new ApproveTreatmentPlanRequest { Version = plan.Version, ItemIds = [plan.Items[0].Id] });

        var edit = await _dentist.PutAsJsonAsync($"/api/treatment-plans/{plan.Id}", Request(approved.Version, Phase(null)));
        Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode);
        Assert.Equal(TreatmentPlanErrorCodes.NotDraft, await CodeAsync(edit));

        var cancelled = await DecideAsync(_dentist, approved, "cancel", new CancelTreatmentPlanRequest { Version = approved.Version, Reason = "Cambió de diagnóstico" });
        Assert.Equal((TreatmentPlanStatuses.Cancelled, "Cambió de diagnóstico"), (cancelled.Status, cancelled.DecisionNote));
        Assert.NotNull(cancelled.CancelledAt);
    }

    [Fact]
    public async Task Approval_NeedsItemsOfThisPlan()
    {
        var empty = await CreateAsync(Request(0, Phase(null)));
        var plan = await CreateAsync();

        var none = await _reception.PostAsJsonAsync($"/api/treatment-plans/{empty.Id}/approve", new ApproveTreatmentPlanRequest { Version = 1, ItemIds = [Guid.NewGuid()] });
        var foreign = await _reception.PostAsJsonAsync($"/api/treatment-plans/{plan.Id}/approve", new ApproveTreatmentPlanRequest { Version = 1, ItemIds = [Guid.NewGuid()] });

        Assert.Equal(TreatmentPlanErrorCodes.Empty, await CodeAsync(none));
        Assert.Equal(TreatmentPlanErrorCodes.InvalidItems, await CodeAsync(foreign));
        Assert.Equal("PT-00002", plan.Number);
    }

    [Fact]
    public async Task Quote_IsAPdf()
    {
        var plan = await CreateAsync();
        await DecideAsync(_reception, plan, "approve", new ApproveTreatmentPlanRequest { Version = plan.Version, ItemIds = [plan.Items[1].Id] });

        var response = await _reception.GetAsync($"/api/treatment-plans/{plan.Id}/quote");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("presupuesto-PT-00001.pdf", response.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(await response.Content.ReadAsByteArrayAsync())[..4], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Admin_WritesPlans()
    {
        using var admin = await TestData.SignedInClientAsync(_factory, UserRole.Admin);

        var response = await admin.PostAsJsonAsync(ListUrl, Request(0, Phase(null)));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Theory]
    [InlineData(UserRole.Receptionist)]
    [InlineData(UserRole.Assistant)]
    public async Task OnlyDentists_WritePlans(UserRole role)
    {
        using var client = await TestData.SignedInClientAsync(_factory, role);
        var plan = await CreateAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(ListUrl, Request(0, Phase(null)))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/treatment-plans/{plan.Id}", Request(1, Phase(null)))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"/api/treatment-plans/{plan.Id}/cancel", new CancelTreatmentPlanRequest { Version = 1, Reason = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/treatment-plans/{plan.Id}")).StatusCode);
    }

    [Fact]
    public async Task Assistant_CannotRecordTheApproval()
    {
        var plan = await CreateAsync();

        var approve = await _assistant.PostAsJsonAsync($"/api/treatment-plans/{plan.Id}/approve", new ApproveTreatmentPlanRequest { Version = 1, ItemIds = [plan.Items[0].Id] });
        var reject = await _assistant.PostAsJsonAsync($"/api/treatment-plans/{plan.Id}/reject", new RejectTreatmentPlanRequest { Version = 1 });

        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (approve.StatusCode, reject.StatusCode));
    }

    [Fact]
    public async Task AnotherClinic_SeesNothing()
    {
        var plan = await CreateAsync();
        using var other = await TestData.SignedInClientAsync(_factory, UserRole.Dentist, "b");

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/treatment-plans/{plan.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/treatment-plans/{plan.Id}/quote")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(ListUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync($"/api/treatment-plans/{plan.Id}", Request(1, Phase(null)))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync(ListUrl, Request(0, Phase(null)))).StatusCode);
    }

    [Fact]
    public async Task WithoutSignIn_IsUnauthorized()
    {
        using var anonymous = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(ListUrl)).StatusCode);
    }

    private async Task<ProcedureDto> ProcedureAsync(string code, decimal price, string unit, params string[] suggestedFor)
    {
        var response = await _admin.PostAsJsonAsync("/api/procedures", new SaveProcedureRequest
        {
            Code = code,
            Name = code,
            Price = price,
            ChargeUnit = unit,
            SuggestedFor = [.. suggestedFor],
        });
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
            SuggestedFor = [.. procedure.SuggestedFor],
        })).EnsureSuccessStatusCode();

    private static TreatmentPlanItemRequest Item(ProcedureDto procedure, int? tooth = null, string? surfaces = null, string? note = null)
        => new() { ProcedureId = procedure.Id, Tooth = tooth, Surfaces = surfaces, Note = note };

    private static TreatmentPhaseRequest Phase(string? name, params TreatmentPlanItemRequest[] items) => new() { Name = name, Items = [.. items] };

    private static SaveTreatmentPlanRequest Request(int version, params TreatmentPhaseRequest[] phases)
        => new() { BaseVersion = version, Title = "Rehabilitación", Phases = [.. phases] };

    private Task<TreatmentPlanDto> CreateAsync()
        => CreateAsync(Request(
            0,
            Phase("Urgencia", Item(_rootCanal, 46)),
            Phase(null, Item(_resin, 16, "dom", "Retocar"), Item(_cleaning))));

    private async Task<TreatmentPlanDto> CreateAsync(SaveTreatmentPlanRequest request)
    {
        var response = await _dentist.PostAsJsonAsync(ListUrl, request);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<TreatmentPlanDto>())!;
    }

    private async Task<TreatmentPlanDto> SaveAsync(Guid id, SaveTreatmentPlanRequest request)
    {
        var response = await _dentist.PutAsJsonAsync($"/api/treatment-plans/{id}", request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<TreatmentPlanDto>())!;
    }

    private static async Task<TreatmentPlanDto> DecideAsync(HttpClient client, TreatmentPlanDto plan, string action, object request)
    {
        var response = await client.PostAsJsonAsync($"/api/treatment-plans/{plan.Id}/{action}", request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<TreatmentPlanDto>())!;
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();
}
