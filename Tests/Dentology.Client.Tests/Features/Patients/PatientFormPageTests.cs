using System.Net;
using Bunit;
using Dentology.Client.Features.Patients;
using Dentology.Client.Shared.Api;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Patients;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Patients;

public class PatientFormPageTests : SpanishTestContext
{
    private readonly FakePatientsApi _api = new();
    private readonly InsuranceProviderDto _salud = new(Guid.NewGuid(), "ARS Demo Salud", true);
    private readonly InsuranceProviderDto _retired = new(Guid.NewGuid(), "ARS Retirada", false);

    public PatientFormPageTests()
    {
        Services.AddSingleton<IPatientsApi>(_api);
        Services.AddSingleton(TimeProvider.System);
        _api.Providers.AddRange([_salud, _retired]);
        AddAuthorization().SetAuthorized("Laura").SetRoles(Roles.Receptionist);
    }

    private static void FillRequired(IRenderedComponent<PatientFormPage> cut)
    {
        cut.Find("input[autocomplete=given-name]").Change("Carla");
        cut.Find("input[autocomplete=family-name]").Change("Méndez");
        cut.Find("input[autocomplete=tel]").Change("809-555-0150");
    }

    [Fact]
    public void EmptyForm_ShowsFieldErrors_AndDoesNotCallTheApi()
    {
        var cut = Render<PatientFormPage>();

        cut.Find("form").Submit();

        Assert.Contains("Revisa los campos marcados.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Escribe los nombres.", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("El teléfono tiene 10 números (809-555-0000).", cut.Markup, StringComparison.Ordinal);
        Assert.Null(_api.LastSaved);
    }

    [Fact]
    public void InactiveInsurers_AreNotOffered_ForNewPatients()
    {
        var cut = Render<PatientFormPage>();

        var options = cut.FindAll("select option").Select(o => o.TextContent).ToList();
        Assert.Contains("ARS Demo Salud", options);
        Assert.DoesNotContain("ARS Retirada", options);
    }

    [Fact]
    public void ValidForm_Creates_AndOpensTheRecord()
    {
        var cut = Render<PatientFormPage>();
        FillRequired(cut);
        cut.FindAll("select")[1].Change(_salud.Id.ToString());
        cut.Find("fieldset:last-of-type input").Change("POL-777");

        cut.Find("form").Submit();

        Assert.Equal("Carla", _api.LastSaved!.FirstName);
        Assert.Equal(_salud.Id, _api.LastSaved.InsuranceProviderId);
        Assert.Equal("POL-777", _api.LastSaved.PolicyNumber);
        Assert.Null(_api.LastSaved.Sex);
        Assert.Matches("/pacientes/[0-9a-f-]{36}$", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void DuplicateNationalId_LinksToTheExistingRecord()
    {
        var existingId = Guid.NewGuid();
        _api.SaveError = FakePatientsApi.Error(HttpStatusCode.Conflict, PatientErrorCodes.NationalIdTaken,
            ("existingPatientId", existingId.ToString()), ("existingRecordNumber", "HC-0001"));
        var cut = Render<PatientFormPage>();
        FillRequired(cut);
        cut.Find("input[inputmode=numeric]").Change("001-0000000-1");

        cut.Find("form").Submit();

        var alert = cut.Find("[role=alert]");
        Assert.Contains("Ya hay un paciente registrado con esta cédula.", alert.TextContent, StringComparison.Ordinal);
        Assert.Equal("Ver ficha HC-0001", alert.QuerySelector("a")!.TextContent);
        Assert.Equal($"pacientes/{existingId}", alert.QuerySelector("a")!.GetAttribute("href"));
    }

    [Fact]
    public void ForbiddenAnswer_SaysTheRoleCannotDoIt()
    {
        _api.SaveError = new ApiError(HttpStatusCode.Forbidden, null, new Dictionary<string, System.Text.Json.JsonElement>());
        var cut = Render<PatientFormPage>();
        FillRequired(cut);

        cut.Find("form").Submit();

        Assert.Equal("Tu rol no permite hacer este cambio.", cut.Find("[role=alert]").TextContent.Trim());
    }

    [Fact]
    public void Edit_PrefillsTheForm_AndKeepsAnInactiveInsurer()
    {
        var id = Guid.NewGuid();
        _api.Records[id] = new PatientDto(id, "HC-0003", "Luis", "Ramírez", "Luis Ramírez", null, null, null, "Male", "809-555-0101",
            null, null, null, new PatientInsuranceDto(_retired.Id, _retired.Name, "OLD-1", DateTime.UtcNow), DateTime.UtcNow);

        var cut = Render<PatientFormPage>(p => p.Add(x => x.Id, id));

        Assert.Equal("Luis", cut.Find("input[autocomplete=given-name]").GetAttribute("value"));
        Assert.Contains("ARS Retirada", cut.FindAll("select option").Select(o => o.TextContent));

        cut.Find("form").Submit();

        Assert.Equal(id, _api.LastUpdatedId);
        Assert.Equal(_retired.Id, _api.LastSaved!.InsuranceProviderId);
        Assert.Equal("OLD-1", _api.LastSaved.PolicyNumber);
    }

    [Fact]
    public void Edit_UnknownPatient_SaysItDoesNotExist()
    {
        var cut = Render<PatientFormPage>(p => p.Add(x => x.Id, Guid.NewGuid()));

        Assert.Equal("Este paciente no existe o no pertenece a tu clínica.", cut.Find("[role=alert]").TextContent);
        Assert.Empty(cut.FindAll("form"));
    }
}
