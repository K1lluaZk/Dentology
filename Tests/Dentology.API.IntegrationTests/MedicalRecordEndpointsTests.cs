using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dentology.Contracts.Dtos.Common;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Domain.Auditing;
using Dentology.Domain.Identity;
using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.API.IntegrationTests;

/// <summary>
/// Anamnesis: Admin, Dentist and Assistant read; only the Dentist edits. Alerts: everyone reads and
/// adds; only the Dentist deactivates. Patients of another clinic answer 404.
/// </summary>
public sealed class MedicalRecordEndpointsTests : IAsyncLifetime, IDisposable
{
    private readonly DentologyApiFactory _factory = new();
    private HttpClient _dentist = null!;
    private HttpClient _reception = null!;
    private PatientDto _patient = null!;

    public async Task InitializeAsync()
    {
        await TestData.SeedAsync(_factory);
        _dentist = await TestData.SignedInClientAsync(_factory, UserRole.Dentist);
        _reception = await TestData.SignedInClientAsync(_factory, UserRole.Receptionist);
        var response = await _reception.PostAsJsonAsync("/api/patients", new SavePatientRequest
        {
            FirstName = "Camila",
            LastName = "Vargas",
            Phone = "809-555-0118",
        });
        _patient = (await response.Content.ReadFromJsonAsync<PatientDto>())!;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose()
    {
        _dentist.Dispose();
        _reception.Dispose();
        _factory.Dispose();
    }

    private string HistoryUrl => $"/api/patients/{_patient.Id}/medical-history";

    private string AlertsUrl => $"/api/patients/{_patient.Id}/medical-alerts";

    [Fact]
    public async Task History_StartsEmpty_AndEachSaveAddsAVersion()
    {
        Assert.Empty((await _dentist.GetFromJsonAsync<List<MedicalHistoryDto>>(HistoryUrl))!);

        var first = await SaveHistoryAsync(baseVersion: 0, medications: "Warfarina 5 mg");
        var second = await SaveHistoryAsync(baseVersion: 1, medications: "Ninguno");

        Assert.Equal(1, first.Version);
        Assert.Equal("Dentist a", first.RecordedBy);
        Assert.Equal(2, second.Version);
        var versions = await _dentist.GetFromJsonAsync<List<MedicalHistoryDto>>(HistoryUrl);
        Assert.Equal([2, 1], versions!.Select(v => v.Version));
        Assert.Equal("Warfarina 5 mg", versions[1].Medications);
    }

    [Fact]
    public async Task History_SavedOnAnOldVersion_Is409()
    {
        await SaveHistoryAsync(baseVersion: 0, medications: "Warfarina 5 mg");

        var response = await _dentist.PutAsJsonAsync(HistoryUrl, new SaveMedicalHistoryRequest { BaseVersion = 0, Medications = "Ninguno" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(MedicalRecordErrorCodes.MedicalHistoryOutdated, await CodeAsync(response));
    }

    [Fact]
    public async Task History_TooLongAnswer_Is400()
    {
        var response = await _dentist.PutAsJsonAsync(HistoryUrl, new SaveMedicalHistoryRequest { Notes = new string('x', 1001) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(UserRole.Admin, HttpStatusCode.OK)]
    [InlineData(UserRole.Dentist, HttpStatusCode.OK)]
    [InlineData(UserRole.Assistant, HttpStatusCode.OK)]
    [InlineData(UserRole.Receptionist, HttpStatusCode.Forbidden)]
    public async Task History_View_ByRole(UserRole role, HttpStatusCode expected)
    {
        using var client = await TestData.SignedInClientAsync(_factory, role);

        Assert.Equal(expected, (await client.GetAsync(HistoryUrl)).StatusCode);
    }

    [Theory]
    [InlineData(UserRole.Receptionist)]
    [InlineData(UserRole.Assistant)]
    public async Task History_OnlyTheDentistEdits(UserRole role)
    {
        using var client = await TestData.SignedInClientAsync(_factory, role);

        var response = await client.PutAsJsonAsync(HistoryUrl, new SaveMedicalHistoryRequest { Medications = "Ninguno" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Alerts_AddedByReception_AreSeenByEveryone_SevereFirst()
    {
        await AddAlertAsync(_reception, "Anticoagulantes (warfarina)", AlertSeverities.Caution);
        var severe = await AddAlertAsync(_reception, "Alergia a la penicilina", AlertSeverities.Severe);

        Assert.Equal("Receptionist a", severe.CreatedBy);
        using var assistant = await TestData.SignedInClientAsync(_factory, UserRole.Assistant);
        var alerts = await assistant.GetFromJsonAsync<List<MedicalAlertDto>>(AlertsUrl);
        Assert.Equal(["Alergia a la penicilina", "Anticoagulantes (warfarina)"], alerts!.Select(a => a.Description));
    }

    [Fact]
    public async Task Alert_WithUnknownSeverity_Is400()
    {
        var response = await _reception.PostAsJsonAsync(AlertsUrl, new CreateMedicalAlertRequest { Description = "Asma", Severity = "Grave" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(MedicalRecordErrorCodes.InvalidAlertSeverity, await CodeAsync(response));
    }

    [Fact]
    public async Task Deactivate_HidesTheAlert_KeepsItInTheHistory_AndAudits()
    {
        var alert = await AddAlertAsync(_reception, "Anticoagulantes", AlertSeverities.Caution);

        var response = await _dentist.PostAsJsonAsync($"{AlertsUrl}/{alert.Id}/deactivate", new DeactivateMedicalAlertRequest { Reason = "Suspendió la warfarina" });

        response.EnsureSuccessStatusCode();
        Assert.Empty((await _reception.GetFromJsonAsync<List<MedicalAlertDto>>(AlertsUrl))!);
        var all = await _reception.GetFromJsonAsync<List<MedicalAlertDto>>($"{AlertsUrl}?includeInactive=true");
        var inactive = Assert.Single(all!);
        Assert.False(inactive.IsActive);
        Assert.Equal("Dentist a", inactive.DeactivatedBy);
        Assert.Equal("Suspendió la warfarina", inactive.DeactivationReason);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<DentologyDbContext>();
        Assert.True(await context.AuditLogs.IgnoreQueryFilters()
            .AnyAsync(l => l.EntityId == alert.Id && l.Action == AuditAction.Updated));
    }

    [Fact]
    public async Task Deactivate_Twice_Is409()
    {
        var alert = await AddAlertAsync(_reception, "Anticoagulantes", AlertSeverities.Caution);
        var url = $"{AlertsUrl}/{alert.Id}/deactivate";
        (await _dentist.PostAsJsonAsync(url, new DeactivateMedicalAlertRequest { Reason = "Ya no aplica" })).EnsureSuccessStatusCode();

        var again = await _dentist.PostAsJsonAsync(url, new DeactivateMedicalAlertRequest { Reason = "Otra vez" });

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(MedicalRecordErrorCodes.AlertAlreadyInactive, await CodeAsync(again));
    }

    [Fact]
    public async Task Deactivate_WithoutReason_Is400()
    {
        var alert = await AddAlertAsync(_reception, "Anticoagulantes", AlertSeverities.Caution);

        var response = await _dentist.PostAsJsonAsync($"{AlertsUrl}/{alert.Id}/deactivate", new DeactivateMedicalAlertRequest { Reason = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Admin_HoldsEveryPermission_EditsHistory_AndDeactivatesAlerts()
    {
        var alert = await AddAlertAsync(_reception, "Anticoagulantes", AlertSeverities.Caution);
        using var admin = await TestData.SignedInClientAsync(_factory, UserRole.Admin);

        var history = await admin.PutAsJsonAsync(HistoryUrl, new SaveMedicalHistoryRequest { Medications = "Ninguno" });
        var deactivate = await admin.PostAsJsonAsync($"{AlertsUrl}/{alert.Id}/deactivate", new DeactivateMedicalAlertRequest { Reason = "Ya no aplica" });

        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);
    }

    [Theory]
    [InlineData(UserRole.Receptionist)]
    [InlineData(UserRole.Assistant)]
    public async Task Deactivate_OnlyTheDentist(UserRole role)
    {
        var alert = await AddAlertAsync(_reception, "Anticoagulantes", AlertSeverities.Caution);
        using var client = await TestData.SignedInClientAsync(_factory, role);

        var response = await client.PostAsJsonAsync($"{AlertsUrl}/{alert.Id}/deactivate", new DeactivateMedicalAlertRequest { Reason = "No" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.Dentist)]
    [InlineData(UserRole.Assistant)]
    public async Task EveryRole_CanAddAlerts(UserRole role)
    {
        using var client = await TestData.SignedInClientAsync(_factory, role);

        var response = await client.PostAsJsonAsync(AlertsUrl, new CreateMedicalAlertRequest { Description = "Asma", Severity = AlertSeverities.Caution });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task AnotherClinic_GetsNotFound_Everywhere()
    {
        var alert = await AddAlertAsync(_reception, "Alergia a la penicilina", AlertSeverities.Severe);
        await SaveHistoryAsync(baseVersion: 0, medications: "Warfarina");
        using var dentistB = await TestData.SignedInClientAsync(_factory, UserRole.Dentist, "b");

        Assert.Equal(HttpStatusCode.NotFound, (await dentistB.GetAsync(HistoryUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await dentistB.PutAsJsonAsync(HistoryUrl, new SaveMedicalHistoryRequest { BaseVersion = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await dentistB.GetAsync(AlertsUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await dentistB.PostAsJsonAsync(AlertsUrl,
            new CreateMedicalAlertRequest { Description = "X", Severity = AlertSeverities.Caution })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await dentistB.PostAsJsonAsync($"{AlertsUrl}/{alert.Id}/deactivate",
            new DeactivateMedicalAlertRequest { Reason = "X" })).StatusCode);
    }

    [Fact]
    public async Task Anonymous_Is401()
    {
        using var client = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(HistoryUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(AlertsUrl)).StatusCode);
    }

    [Fact]
    public async Task PatientList_CountsActiveAlerts_AndFiltersByThem()
    {
        await AddAlertAsync(_reception, "Alergia a la penicilina", AlertSeverities.Severe);
        await AddAlertAsync(_reception, "Asma", AlertSeverities.Caution);
        var inactive = await AddAlertAsync(_reception, "Embarazo", AlertSeverities.Caution);
        (await _dentist.PostAsJsonAsync($"{AlertsUrl}/{inactive.Id}/deactivate", new DeactivateMedicalAlertRequest { Reason = "Dio a luz" }))
            .EnsureSuccessStatusCode();
        await _reception.PostAsJsonAsync("/api/patients", new SavePatientRequest { FirstName = "Luis", LastName = "Ramírez", Phone = "8095550190" });

        var all = await _reception.GetFromJsonAsync<PagedResult<PatientListItemDto>>("/api/patients");
        var withAlerts = await _reception.GetFromJsonAsync<PagedResult<PatientListItemDto>>("/api/patients?withMedicalAlerts=true");

        Assert.Equal(2, all!.Total);
        Assert.Equal(2, all.Items.Single(p => p.Id == _patient.Id).ActiveAlertCount);
        Assert.Equal(0, all.Items.Single(p => p.Id != _patient.Id).ActiveAlertCount);
        Assert.Equal(_patient.Id, Assert.Single(withAlerts!.Items).Id);
    }

    private async Task<MedicalHistoryDto> SaveHistoryAsync(int baseVersion, string medications)
    {
        var response = await _dentist.PutAsJsonAsync(HistoryUrl, new SaveMedicalHistoryRequest
        {
            BaseVersion = baseVersion,
            Medications = medications,
            Allergies = "Penicilina",
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<MedicalHistoryDto>())!;
    }

    private async Task<MedicalAlertDto> AddAlertAsync(HttpClient client, string description, string severity)
    {
        var response = await client.PostAsJsonAsync(AlertsUrl, new CreateMedicalAlertRequest { Description = description, Severity = severity });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MedicalAlertDto>())!;
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return problem.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }
}
