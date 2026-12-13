using System.Net;
using Bunit;
using Dentology.Client.Features.Clinical;
using Dentology.Client.Features.Patients;
using Dentology.Client.Shared;
using Dentology.Client.Tests.Features.Patients;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Contracts.Dtos.Patients;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Clinical;

/// <summary>Camila Vargas (HC-0184): her chart is edited by her dentist and only read by the assistant and admin.</summary>
public class OdontogramPageTests : SpanishTestContext
{
    private static readonly DateTime November = new(2026, 11, 2, 15, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime December = new(2026, 12, 1, 15, 0, 0, DateTimeKind.Utc);

    private readonly FakeOdontogramApi _api = new();
    private readonly FakePatientsApi _patients = new();

    public OdontogramPageTests()
    {
        _patients.Records[FakeOdontogramApi.PatientId] = new PatientDto(
            FakeOdontogramApi.PatientId, "HC-0184", "Camila", "Vargas", "Camila Vargas", null, new DateOnly(1992, 3, 14), 34, "Female",
            null, null, null, null, null, DateTime.UtcNow);
        Services.AddSingleton<IOdontogramApi>(_api);
        Services.AddSingleton<IPatientsApi>(_patients);
        JSInterop.SetupVoid(BrowserFiles.SaveFunction, _ => true);
    }

    private IRenderedComponent<OdontogramPage> RenderAs(string role, string uri = "pacientes/x/odontograma")
    {
        AddAuthorization().SetAuthorized("Usuario").SetRoles(role);
        Services.GetRequiredService<NavigationManager>().NavigateTo(uri);
        return Render<OdontogramPage>(p => p.Add(x => x.PatientId, FakeOdontogramApi.PatientId));
    }

    private static void Click(IRenderedComponent<OdontogramPage> cut, string text)
        => cut.InvokeAsync(() => cut.FindAll("button").First(b => b.TextContent.Trim() == text).Click());

    private static void Tap(IRenderedComponent<OdontogramPage> cut, int tooth, char surface)
        => cut.InvokeAsync(() => cut.Find($"polygon[data-tooth='{tooth}'][data-surface='{surface}']").Click());

    private void SeedTwoVersions()
    {
        _api.Seed(November, Dentitions.Permanent, new ToothMarkDto(16, "O", ToothConditionNames.Caries, MarkStatuses.Finding, null));
        _api.Seed(December, Dentitions.Permanent, new ToothMarkDto(16, "O", ToothConditionNames.Filling, MarkStatuses.Done, null));
    }

    [Fact]
    public void Dentist_ChartsACaries_AndSavesTheFirstVersion()
    {
        var cut = RenderAs(Roles.Dentist);
        Assert.Equal("Sin marcas: todos los dientes sanos.", cut.Find(".marks-card p").TextContent);
        Assert.True(cut.Find("button.save").HasAttribute("disabled"));

        Tap(cut, 16, 'O');
        Tap(cut, 16, 'M');
        Assert.Equal("Diente 16", cut.Find("#tooth-title").TextContent);
        Click(cut, "Agregar");
        cut.InvokeAsync(() => cut.Find(".version-note textarea").Change("Primera consulta"));
        Click(cut, "Guardar versión");

        var saved = Assert.Single(_api.Saved);
        Assert.Equal(0, saved.BaseVersion);
        Assert.Equal("Primera consulta", saved.Note);
        var mark = Assert.Single(saved.Marks);
        Assert.Equal((16, "MO", ToothConditionNames.Caries, MarkStatuses.Finding), (mark.Tooth, mark.Surfaces, mark.Condition, mark.Status));
        Assert.Equal("Se guardó la versión 1 del odontograma.", cut.Find(".alert-success").TextContent);
        Assert.True(cut.Find("button.save").HasAttribute("disabled"));
        Assert.Contains("v1", cut.Find("select.versions").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Caries_WithoutSurfaces_IsExplained()
    {
        var cut = RenderAs(Roles.Dentist);

        cut.InvokeAsync(() => cut.Find("g.tooth-label[data-tooth='26']").Click());
        Click(cut, "Agregar");

        Assert.Equal("Esta condición necesita al menos una superficie.", cut.Find(".add-mark [role=alert]").TextContent);
        Assert.True(cut.Find("button.save").HasAttribute("disabled"));
    }

    [Fact]
    public void ChoosingACondition_SetsItsUsualStatus_AndWholeToothConditionsHideTheSurfaces()
    {
        var cut = RenderAs(Roles.Dentist);
        cut.InvokeAsync(() => cut.Find("g.tooth-label[data-tooth='46']").Click());

        Click(cut, "Endodoncia");

        Assert.Equal("true", cut.Find("button.status-done").GetAttribute("aria-pressed"));
        Assert.Empty(cut.FindAll(".surfaces"));
        Click(cut, "Agregar");
        Assert.Contains("Endodoncia · Realizado", cut.Find(".tooth-marks").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Dentist_RemovesAMark_AndTheChangeCanBeSaved()
    {
        SeedTwoVersions();
        var cut = RenderAs(Roles.Dentist);
        cut.InvokeAsync(() => cut.Find("g.tooth-label[data-tooth='16']").Click());

        Click(cut, "Quitar");
        Click(cut, "Guardar versión");

        var saved = Assert.Single(_api.Saved);
        Assert.Equal(2, saved.BaseVersion);
        Assert.Empty(saved.Marks);
    }

    [Fact]
    public void ChangingTheDentition_ShowsTheChildTeeth()
    {
        var cut = RenderAs(Roles.Dentist);

        Click(cut, "Mixta");

        Assert.Equal(52, cut.FindAll("g.tooth-label").Count);
        Assert.False(cut.Find("button.save").HasAttribute("disabled"));
    }

    [Fact]
    public void TheAdmin_CanChart()
    {
        SeedTwoVersions();
        var cut = RenderAs(Roles.Admin);

        Assert.NotEmpty(cut.FindAll("button.save"));
        Assert.Empty(cut.FindAll(".read-only-hint"));
    }

    [Theory]
    [InlineData(Roles.Assistant)]
    public void OtherClinicalRoles_OnlyRead(string role)
    {
        SeedTwoVersions();
        var cut = RenderAs(role);

        Assert.Empty(cut.FindAll("button.save"));
        Assert.Equal("Solo lectura: el odontograma lo edita el dentista.", cut.Find(".read-only-hint").TextContent);
        cut.InvokeAsync(() => cut.Find("g.tooth-label[data-tooth='16']").Click());
        Assert.Contains("Obturación / resina O · Realizado", cut.Find(".tooth-marks").TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".add-mark"));
        Assert.Empty(cut.FindAll(".tooth-marks button"));
        Assert.All(cut.FindAll(".dentitions button"), b => Assert.True(b.HasAttribute("disabled")));
    }

    [Fact]
    public void PickingAnOlderVersion_ShowsItReadOnly_UntilBackToTheCurrent()
    {
        SeedTwoVersions();
        var cut = RenderAs(Roles.Dentist);

        cut.InvokeAsync(() => cut.Find("select.versions").Change("1"));

        Assert.StartsWith("Estás viendo la versión 1 del 2 nov 2026", cut.Find(".old-version").TextContent.Trim(), StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("button.save"));
        Assert.Contains("Caries", cut.Find(".marks-table").TextContent, StringComparison.Ordinal);

        Click(cut, "Ver la actual");
        Assert.Empty(cut.FindAll(".old-version"));
        Assert.Contains("Obturación", cut.Find(".marks-table").TextContent, StringComparison.Ordinal);
        Assert.NotNull(cut.Find("button.save"));
    }

    [Fact]
    public void AsOfADate_ShowsTheVersionInForceThatDay()
    {
        SeedTwoVersions();
        var cut = RenderAs(Roles.Dentist);

        cut.InvokeAsync(() => cut.Find("input.as-of").Change("2026-11-20"));
        Assert.Contains("versión 1", cut.Find(".old-version").TextContent, StringComparison.Ordinal);

        cut.InvokeAsync(() => cut.Find("input.as-of").Change("2026-10-01"));
        Assert.StartsWith("No había odontograma registrado a esa fecha.", cut.Find(".old-version").TextContent.Trim(), StringComparison.Ordinal);

        cut.InvokeAsync(() => cut.Find("input.as-of").Change("2026-12-10"));
        Assert.Empty(cut.FindAll(".old-version"));
    }

    [Fact]
    public void AsOf_PicksTheNewestVersionOnOrBeforeTheDay()
    {
        List<OdontogramVersionDto> versions =
        [
            new(2, December, null, null, 0, 1),
            new(1, November, null, null, 1, 0),
        ];

        Assert.Equal(0, OdontogramPage.AsOf(versions, new DateOnly(2026, 11, 1)));
        Assert.Equal(1, OdontogramPage.AsOf(versions, new DateOnly(2026, 11, 2)));
        Assert.Equal(1, OdontogramPage.AsOf(versions, new DateOnly(2026, 11, 30)));
        Assert.Equal(2, OdontogramPage.AsOf(versions, new DateOnly(2027, 1, 1)));
    }

    [Fact]
    public void SomeoneSavedFirst_ExplainsAndOffersTheLatest()
    {
        SeedTwoVersions();
        _api.SaveError = FakeClinicalApi.Problem(HttpStatusCode.Conflict, OdontogramErrorCodes.Outdated);
        var cut = RenderAs(Roles.Dentist);
        Click(cut, "Mixta");

        Click(cut, "Guardar versión");

        Assert.StartsWith("Otra persona guardó una versión más reciente", cut.Find(".alert-error").TextContent.Trim(), StringComparison.Ordinal);
        _api.SaveError = null;
        Click(cut, "Cargar la versión más reciente");
        Assert.Empty(cut.FindAll(".alert-error"));
        Assert.True(cut.Find("button.save").HasAttribute("disabled"));
    }

    [Fact]
    public void FromTheTreatmentScreen_TheVersionIsTiedToTheVisit_AndBackGoesThere()
    {
        var visit = Guid.NewGuid();
        var cut = RenderAs(Roles.Dentist, $"pacientes/x/odontograma?cita={visit}");

        Assert.Equal($"atencion/{visit}", cut.Find("a.btn").GetAttribute("href"));
        Click(cut, "Temporal");
        Click(cut, "Guardar versión");
        Assert.Equal(visit, Assert.Single(_api.Saved).AppointmentId);
    }

    [Fact]
    public void Pdf_DownloadsTheVersionShown()
    {
        SeedTwoVersions();
        var cut = RenderAs(Roles.Assistant);
        cut.InvokeAsync(() => cut.Find("select.versions").Change("1"));

        Click(cut, "Descargar PDF");

        Assert.Equal([1], _api.PdfRequests);
        Assert.Equal("odontograma-HC-0184-v1.pdf", JSInterop.VerifyInvoke(BrowserFiles.SaveFunction).Arguments[0]);
    }

    [Fact]
    public void Pdf_IsUnavailable_BeforeTheFirstVersion()
    {
        var cut = RenderAs(Roles.Dentist);

        Assert.True(cut.FindAll("button").First(b => b.TextContent.Trim() == "Descargar PDF").HasAttribute("disabled"));
    }

    [Fact]
    public void UnknownPatient_SaysSo()
    {
        AddAuthorization().SetAuthorized("Usuario").SetRoles(Roles.Dentist);

        var cut = Render<OdontogramPage>(p => p.Add(x => x.PatientId, Guid.NewGuid()));

        Assert.NotEmpty(cut.Find(".alert-error").TextContent);
        Assert.Empty(cut.FindAll("svg"));
    }

    [Theory]
    [InlineData(Roles.Dentist, true)]
    [InlineData(Roles.Assistant, false)]
    public void Dentists_CanStartAPlanFromTheChart(string role, bool sees)
    {
        var cut = RenderAs(role);

        Assert.Equal(sees, cut.FindAll($"a.new-plan[href='pacientes/{FakeOdontogramApi.PatientId}/planes/nuevo']").Count == 1);
    }
}
