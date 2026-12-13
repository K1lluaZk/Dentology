using System.Net;
using Bunit;
using Dentology.Client.Features.Patients;
using Dentology.Client.Shared.Api;
using Dentology.Client.Shared.Auth;
using Dentology.Client.Tests.Auth;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Patients;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Patients;

public class PatientListPageTests : SpanishTestContext
{
    private readonly FakePatientsApi _api = new();

    public PatientListPageTests()
    {
        Services.AddSingleton<IPatientsApi>(_api);
        Services.AddSingleton<ISessionService>(new FakeSessionService());
        _api.Providers.Add(new InsuranceProviderDto(Guid.NewGuid(), "ARS Demo Salud", true));
        _api.Patients.Add(FakePatientsApi.Row("Ana Ramírez", "ARS Demo Salud", 1));
        _api.Patients.Add(FakePatientsApi.Row("José Batista", null, 2) with { ActiveAlertCount = 2 });
    }

    private IRenderedComponent<PatientListPage> RenderList()
        => Render<PatientListPage>(p => p.Add(x => x.SearchDelay, TimeSpan.Zero));

    [Fact]
    public void ShowsOneRowPerPatient_WithPrivadoForNoInsurance()
    {
        AddAuthorization().SetAuthorized("Laura").SetRoles(Roles.Receptionist);

        var cut = RenderList();

        var rows = cut.FindAll("tbody tr");
        Assert.Equal(2, rows.Count);
        Assert.Contains("Ana Ramírez", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("HC-0001", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("Privado", rows[1].TextContent, StringComparison.Ordinal);
        Assert.Contains("40 años", rows[1].TextContent, StringComparison.Ordinal);
        Assert.Equal("Mostrando 1–2 de 2", cut.Find(".pager .muted").TextContent);
    }

    [Fact]
    public void ListsInsurers_InTheFilter()
    {
        AddAuthorization().SetAuthorized("Laura").SetRoles(Roles.Receptionist);

        var cut = RenderList();

        var options = cut.FindAll("select option").Select(o => o.TextContent).ToList();
        Assert.Equal(["Seguro: todos", "Privado", "ARS Demo Salud"], options);
    }

    [Fact]
    public void Typing_SearchesByName()
    {
        AddAuthorization().SetAuthorized("Laura").SetRoles(Roles.Receptionist);
        var cut = RenderList();

        cut.Find("input[type=search]").Input("batista");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("tbody tr")));
        Assert.Contains("José Batista", cut.Find("tbody tr").TextContent, StringComparison.Ordinal);
        Assert.Equal("batista", _api.Queries[^1].Search);
        Assert.Equal(1, _api.Queries[^1].Page);
    }

    [Fact]
    public void InsuranceFilter_SendsTheChoice()
    {
        AddAuthorization().SetAuthorized("Laura").SetRoles(Roles.Receptionist);
        var cut = RenderList();

        cut.Find("select").Change(PatientsApi.WithoutInsurance);

        Assert.Equal(PatientsApi.WithoutInsurance, _api.Queries[^1].InsuranceFilter);
        Assert.Single(cut.FindAll("tbody tr"));
    }

    [Fact]
    public void NoMatches_SaysSo()
    {
        AddAuthorization().SetAuthorized("Laura").SetRoles(Roles.Receptionist);
        var cut = RenderList();

        cut.Find("input[type=search]").Input("zzz");

        cut.WaitForAssertion(() => Assert.Equal("Ningún paciente coincide con la búsqueda.", cut.Find("[role=status]").TextContent.Trim()));
    }

    [Fact]
    public void EmptyClinic_SaysThereAreNoPatientsYet()
    {
        _api.Patients.Clear();
        AddAuthorization().SetAuthorized("Laura").SetRoles(Roles.Receptionist);

        var cut = RenderList();

        Assert.Equal("Todavía no hay pacientes registrados.", cut.Find("[role=status]").TextContent.Trim());
    }

    [Fact]
    public void ApiDown_ShowsANetworkMessage()
    {
        _api.SearchError = ApiError.Network;
        AddAuthorization().SetAuthorized("Laura").SetRoles(Roles.Receptionist);

        var cut = RenderList();

        Assert.StartsWith("No se pudo conectar con el servidor", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void ServerError_ShowsALoadError()
    {
        _api.SearchError = new ApiError(HttpStatusCode.InternalServerError, null, new Dictionary<string, System.Text.Json.JsonElement>());
        AddAuthorization().SetAuthorized("Laura").SetRoles(Roles.Receptionist);

        var cut = RenderList();

        Assert.Equal("No se pudieron cargar los datos. Inténtalo de nuevo.", cut.Find("[role=alert]").TextContent);
    }

    [Fact]
    public void Pager_LoadsTheNextPage()
    {
        for (var i = 3; i <= 25; i++)
        {
            _api.Patients.Add(FakePatientsApi.Row($"Paciente {i}", null, i));
        }

        AddAuthorization().SetAuthorized("Laura").SetRoles(Roles.Receptionist);
        var cut = RenderList();

        cut.FindAll(".pager-buttons button")[1].Click();

        Assert.Equal(2, _api.Queries[^1].Page);
        Assert.Equal("Mostrando 21–25 de 25", cut.Find(".pager .muted").TextContent);
        Assert.False(cut.FindAll(".pager-buttons button")[0].HasAttribute("disabled"));
        Assert.True(cut.FindAll(".pager-buttons button")[1].HasAttribute("disabled"));
    }

    [Theory]
    [InlineData(Roles.Admin, true)]
    [InlineData(Roles.Dentist, true)]
    [InlineData(Roles.Receptionist, true)]
    [InlineData(Roles.Assistant, false)]
    public void NewPatientButton_OnlyForRolesThatManagePatients(string role, bool shown)
    {
        AddAuthorization().SetAuthorized("Usuario").SetRoles(role);

        var cut = RenderList();

        Assert.Equal(shown, cut.FindAll("a[href='pacientes/nuevo']").Count == 1);
    }

    [Theory]
    [InlineData(Roles.Admin, true)]
    [InlineData(Roles.Dentist, false)]
    [InlineData(Roles.Receptionist, false)]
    public void ImportButton_OnlyForTheAdmin(string role, bool shown)
    {
        AddAuthorization().SetAuthorized("Usuario").SetRoles(role);

        var cut = RenderList();

        Assert.Equal(shown, cut.FindAll("a[href='pacientes/importar']").Count == 1);
    }

    [Fact]
    public void PatientsWithAlerts_AreMarked_WithText()
    {
        AddAuthorization().SetAuthorized("Laura").SetRoles(Roles.Receptionist);

        var cut = RenderList();

        var rows = cut.FindAll("tbody tr");
        Assert.Empty(rows[0].QuerySelectorAll(".alert-pill"));
        Assert.Equal("2 alertas médicas", rows[1].QuerySelector(".alert-pill .visually-hidden")!.TextContent);
    }

    [Fact]
    public void AlertsFilter_TogglesTheQuery()
    {
        AddAuthorization().SetAuthorized("Laura").SetRoles(Roles.Receptionist);
        var cut = RenderList();

        cut.Find(".alerts-filter").Click();

        Assert.True(_api.Queries[^1].WithMedicalAlerts);
        Assert.Equal("true", cut.Find(".alerts-filter").GetAttribute("aria-pressed"));
        Assert.Single(cut.FindAll("tbody tr"));

        cut.Find(".alerts-filter").Click();

        Assert.False(_api.Queries[^1].WithMedicalAlerts);
        Assert.Equal(2, cut.FindAll("tbody tr").Count);
    }
}
