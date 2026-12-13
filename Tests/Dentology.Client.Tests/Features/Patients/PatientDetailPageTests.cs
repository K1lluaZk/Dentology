using Bunit;
using Dentology.Client.Features.Patients;
using Dentology.Client.Shared.Api;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Patients;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Patients;

public class PatientDetailPageTests : SpanishTestContext
{
    private readonly FakePatientsApi _api = new();
    private readonly FakeMedicalRecordsApi _records = new();
    private readonly PatientDto _patient = new(
        Guid.NewGuid(), "HC-0005", "María", "Vargas", "María Vargas", "001-2345678-9", new DateOnly(1990, 3, 15), 36, "Female",
        "809-555-0118", "maria@correo.do", "Calle 1, Santo Domingo", new EmergencyContactDto("Pedro Vargas", "Esposo", "829-555-0100"),
        new PatientInsuranceDto(Guid.NewGuid(), "ARS Demo Plus", "POL-123", new DateTime(2026, 1, 10, 12, 0, 0, DateTimeKind.Utc)),
        new DateTime(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc));

    private readonly Clinical.FakeClinicalApi _clinical = new();

    public PatientDetailPageTests()
    {
        Services.AddSingleton<IPatientsApi>(_api);
        Services.AddSingleton<IMedicalRecordsApi>(_records);
        Services.AddSingleton<Dentology.Client.Features.Clinical.IClinicalApi>(_clinical);
        Services.AddSingleton<Dentology.Client.Features.TreatmentPlans.ITreatmentPlansApi>(new TreatmentPlans.FakeTreatmentPlansApi([]));
        _api.Records[_patient.Id] = _patient;
    }

    [Fact]
    public void ShowsTheRecord()
    {
        AddAuthorization().SetAuthorized("Laura").SetRoles(Roles.Receptionist);

        var cut = Render<PatientDetailPage>(p => p.Add(x => x.Id, _patient.Id));

        Assert.Equal("María Vargas", cut.Find("h1").TextContent);
        Assert.Contains("HC-0005", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("001-2345678-9", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Femenino", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("36 años", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("ARS Demo Plus", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("POL-123", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Pedro Vargas (Esposo)", cut.Markup, StringComparison.Ordinal);
        Assert.Single(cut.FindAll($"a[href='pacientes/{_patient.Id}/editar']"));
    }

    [Fact]
    public void WithoutInsuranceOrContact_SaysPrivado()
    {
        _api.Records[_patient.Id] = _patient with { Insurance = null, EmergencyContact = null, Email = null };
        AddAuthorization().SetAuthorized("Laura").SetRoles(Roles.Receptionist);

        var cut = Render<PatientDetailPage>(p => p.Add(x => x.Id, _patient.Id));

        Assert.Contains("Privado: sin seguro médico.", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Sin registrar", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Assistant_CannotEdit()
    {
        AddAuthorization().SetAuthorized("Ana").SetRoles(Roles.Assistant);

        var cut = Render<PatientDetailPage>(p => p.Add(x => x.Id, _patient.Id));

        Assert.Empty(cut.FindAll($"a[href='pacientes/{_patient.Id}/editar']"));
    }

    [Fact]
    public void UnknownPatient_SaysItDoesNotExist()
    {
        AddAuthorization().SetAuthorized("Laura").SetRoles(Roles.Receptionist);

        var cut = Render<PatientDetailPage>(p => p.Add(x => x.Id, Guid.NewGuid()));

        Assert.Equal("Este paciente no existe o no pertenece a tu clínica.", cut.Find("[role=alert]").TextContent);
    }

    [Fact]
    public void ApiDown_ShowsANetworkMessage()
    {
        _api.GetError = ApiError.Network;
        AddAuthorization().SetAuthorized("Laura").SetRoles(Roles.Receptionist);

        var cut = Render<PatientDetailPage>(p => p.Add(x => x.Id, _patient.Id));

        Assert.StartsWith("No se pudo conectar con el servidor", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void ActiveAlerts_ShowTheRedBanner_SevereMarked()
    {
        _records.Alerts.Add(FakeMedicalRecordsApi.Alert("Alergia a la penicilina", AlertSeverities.Severe));
        _records.Alerts.Add(FakeMedicalRecordsApi.Alert("Anticoagulantes (warfarina)", AlertSeverities.Caution));
        _records.Alerts.Add(FakeMedicalRecordsApi.Alert("Embarazo", AlertSeverities.Caution, active: false));
        AddAuthorization().SetAuthorized("Laura").SetRoles(Roles.Receptionist);

        var cut = Render<PatientDetailPage>(p => p.Add(x => x.Id, _patient.Id));

        var banner = cut.Find(".medical-banner");
        Assert.Equal("Alertas médicas · 2", banner.QuerySelector("h2")!.TextContent);
        Assert.Equal(2, banner.QuerySelectorAll("li").Length);
        Assert.Contains("(Grave)", banner.QuerySelector("li.severe")!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Embarazo", banner.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void NoActiveAlerts_NoBanner()
    {
        _records.Alerts.Add(FakeMedicalRecordsApi.Alert("Embarazo", AlertSeverities.Caution, active: false));
        AddAuthorization().SetAuthorized("Laura").SetRoles(Roles.Receptionist);

        var cut = Render<PatientDetailPage>(p => p.Add(x => x.Id, _patient.Id));

        Assert.Empty(cut.FindAll(".medical-banner"));
        Assert.Contains("Sin alertas médicas activas.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void AlertsThatFailToLoad_AreReported_NotHidden()
    {
        _records.AlertsError = ApiError.Network;
        AddAuthorization().SetAuthorized("Laura").SetRoles(Roles.Receptionist);

        var cut = Render<PatientDetailPage>(p => p.Add(x => x.Id, _patient.Id));

        Assert.StartsWith("No se pudieron cargar las alertas médicas", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Receptionist_DoesNotSeeTheAnamnesis()
    {
        _records.History.Add(FakeMedicalRecordsApi.Version(1, "Warfarina"));
        AddAuthorization().SetAuthorized("Laura").SetRoles(Roles.Receptionist);

        var cut = Render<PatientDetailPage>(p => p.Add(x => x.Id, _patient.Id));

        Assert.Empty(cut.FindAll(".history-card"));
    }

    [Theory]
    [InlineData(Roles.Admin, false)]
    [InlineData(Roles.Assistant, false)]
    [InlineData(Roles.Dentist, true)]
    public void ClinicalRoles_SeeTheAnamnesis_OnlyTheDentistEdits(string role, bool canEdit)
    {
        _records.History.Add(FakeMedicalRecordsApi.Version(1, "Warfarina"));
        AddAuthorization().SetAuthorized("Usuario").SetRoles(role);

        var cut = Render<PatientDetailPage>(p => p.Add(x => x.Id, _patient.Id));

        Assert.Contains("Warfarina", cut.Find(".history-card").TextContent, StringComparison.Ordinal);
        Assert.Equal(canEdit, cut.FindAll($"a[href='pacientes/{_patient.Id}/anamnesis']").Count == 1);
    }

    [Theory]
    [InlineData(Roles.Admin, true)]
    [InlineData(Roles.Assistant, true)]
    [InlineData(Roles.Dentist, true)]
    [InlineData(Roles.Receptionist, false)]
    public void ClinicalRoles_SeeTheOdontogramLink(string role, bool sees)
    {
        AddAuthorization().SetAuthorized("Usuario").SetRoles(role);

        var cut = Render<PatientDetailPage>(p => p.Add(x => x.Id, _patient.Id));

        Assert.Equal(sees, cut.FindAll($"a[href='pacientes/{_patient.Id}/odontograma']").Count == 1);
    }

    [Theory]
    [InlineData(Roles.Dentist, true)]
    [InlineData(Roles.Receptionist, false)]
    [InlineData(Roles.Assistant, false)]
    public void EveryRoleSeesThePlans_OnlyDentistsStartOne(string role, bool canStart)
    {
        AddAuthorization().SetAuthorized("Usuario").SetRoles(role);

        var cut = Render<PatientDetailPage>(p => p.Add(x => x.Id, _patient.Id));

        Assert.Single(cut.FindAll(".plans"));
        Assert.Equal(canStart, cut.FindAll("a.new-plan").Count == 1);
    }
}
