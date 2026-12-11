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
    private readonly PatientDto _patient = new(
        Guid.NewGuid(), "HC-0005", "María", "Vargas", "María Vargas", "001-2345678-9", new DateOnly(1990, 3, 15), 36, "Female",
        "809-555-0118", "maria@correo.do", "Calle 1, Santo Domingo", new EmergencyContactDto("Pedro Vargas", "Esposo", "829-555-0100"),
        new PatientInsuranceDto(Guid.NewGuid(), "ARS Demo Plus", "POL-123", new DateTime(2026, 1, 10, 12, 0, 0, DateTimeKind.Utc)),
        new DateTime(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc));

    public PatientDetailPageTests()
    {
        Services.AddSingleton<IPatientsApi>(_api);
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
}
