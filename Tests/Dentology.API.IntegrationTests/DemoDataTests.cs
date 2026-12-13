using System.Net.Http.Headers;
using System.Net.Http.Json;
using Dentology.Contracts.Dtos.Auth;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Contracts.Dtos.Common;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Contracts.Dtos.Scheduling;
using Microsoft.AspNetCore.Hosting;

namespace Dentology.API.IntegrationTests;

/// <summary>The Development seed: demo users, patients, anamnesis and alerts, reachable through the API.</summary>
public sealed class DemoDataTests : IDisposable
{
    private const string DemoPassword = "Demo1234";
    private readonly SeededApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task DemoPatients_ComeWithAlertsAndAnamnesis()
    {
        using var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Email = "dentista@dentology.local", Password = DemoPassword });
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<SessionResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);

        var patients = await client.GetFromJsonAsync<PagedResult<PatientListItemDto>>("/api/patients?pageSize=100");
        var withAlerts = await client.GetFromJsonAsync<PagedResult<PatientListItemDto>>("/api/patients?withMedicalAlerts=true");
        var camila = patients!.Items.Single(p => p.RecordNumber == "HC-0001");
        var alerts = await client.GetFromJsonAsync<List<MedicalAlertDto>>($"/api/patients/{camila.Id}/medical-alerts");
        var history = await client.GetFromJsonAsync<List<MedicalHistoryDto>>($"/api/patients/{camila.Id}/medical-history");

        Assert.Equal(8, patients.Total);
        Assert.Equal(3, withAlerts!.Total);
        Assert.Equal(2, camila.ActiveAlertCount);
        Assert.Equal(AlertSeverities.Severe, alerts![0].Severity);
        Assert.Equal("Warfarina 5 mg diaria", Assert.Single(history!).Medications);
    }

    [Fact]
    public async Task DemoAgenda_HasChairsDentistsAndTodaysAppointments()
    {
        using var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Email = "recepcion@dentology.local", Password = DemoPassword });
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<SessionResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);

        var agenda = await client.GetFromJsonAsync<AgendaDto>("/api/agenda");

        Assert.Equal(["Sillón 01", "Sillón 02", "Sillón 03"], agenda!.Chairs.Select(c => c.Name));
        Assert.Equal(["Dr. Carlos Méndez", "Dra. Ana Gómez"], agenda.Dentists.Select(d => d.FullName));
        Assert.All(agenda.Dentists, d => Assert.NotEmpty(d.WorkingPeriods));
        if (agenda.Date.DayOfWeek != DayOfWeek.Sunday)
        {
            Assert.Equal(7, agenda.Appointments.Count);
            Assert.Single(agenda.Appointments, a => a.Status == "Cancelled");
            Assert.Single(agenda.Blocks);
        }
    }

    [Fact]
    public async Task DemoCatalog_SuggestsTreatmentsForFindings()
    {
        using var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Email = "dentista@dentology.local", Password = DemoPassword });
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<SessionResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);

        var catalog = (await client.GetFromJsonAsync<List<ProcedureDto>>("/api/procedures"))!;

        Assert.Equal([ToothConditionNames.Caries, ToothConditionNames.Filling, ToothConditionNames.Fracture], catalog.Single(p => p.Code == "RES-01").SuggestedFor);
        Assert.Equal(["END-01", "END-02"], catalog.Where(p => p.SuggestedFor.Contains(ToothConditionNames.RootCanal)).Select(p => p.Code));
        Assert.Empty(catalog.Single(p => p.Code == "CON-01").SuggestedFor);
    }

    private sealed class SeededApiFactory : DentologyApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseEnvironment("Development");
            builder.UseSetting("DevSeed:Password", DemoPassword);
        }
    }
}
