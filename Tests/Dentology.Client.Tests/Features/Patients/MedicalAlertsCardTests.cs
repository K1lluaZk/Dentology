using System.Net;
using Bunit;
using Dentology.Client.Features.Patients;
using Dentology.Client.Shared.Api;
using Dentology.Contracts.Dtos.Patients;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Patients;

public class MedicalAlertsCardTests : SpanishTestContext
{
    private readonly Guid _patientId = Guid.NewGuid();
    private readonly FakeMedicalRecordsApi _api = new();
    private int _changes;

    public MedicalAlertsCardTests() => Services.AddSingleton<IMedicalRecordsApi>(_api);

    private IRenderedComponent<MedicalAlertsCard> RenderCard(bool canAdd = true, bool canDeactivate = false)
        => Render<MedicalAlertsCard>(p => p
            .Add(x => x.PatientId, _patientId)
            .Add(x => x.Alerts, _api.Alerts.ToList())
            .Add(x => x.CanAdd, canAdd)
            .Add(x => x.CanDeactivate, canDeactivate)
            .Add(x => x.Changed, () => _changes++));

    [Fact]
    public void ShowsSeverityAsText_AndWhoRecordedIt()
    {
        _api.Alerts.Add(FakeMedicalRecordsApi.Alert("Alergia a la penicilina", AlertSeverities.Severe));

        var cut = RenderCard();

        var item = cut.Find(".alert-item");
        Assert.Equal("Grave", item.QuerySelector(".badge")!.TextContent.Trim());
        Assert.Equal("Registrada 12 nov 2026 · Laura Peña", item.QuerySelector(".alert-meta")!.TextContent);
    }

    [Fact]
    public void Add_SendsTheAlert_AndAsksToReload()
    {
        var cut = RenderCard();

        cut.Find(".add-alert").Click();
        cut.Find(".alert-form input").Change("Anticoagulantes (warfarina)");
        cut.Find(".alert-form select").Change(AlertSeverities.Caution);
        cut.Find(".alert-form").Submit();

        Assert.Equal("Anticoagulantes (warfarina)", _api.LastAddedAlert!.Description);
        Assert.Equal(AlertSeverities.Caution, _api.LastAddedAlert.Severity);
        Assert.Equal(1, _changes);
        Assert.Empty(cut.FindAll(".alert-form"));
    }

    [Fact]
    public void Add_WithoutDescription_ShowsAnError()
    {
        var cut = RenderCard();

        cut.Find(".add-alert").Click();
        cut.Find(".alert-form").Submit();

        Assert.Contains("Describe la alerta.", cut.Markup, StringComparison.Ordinal);
        Assert.Null(_api.LastAddedAlert);
    }

    [Fact]
    public void Add_Rejected_SaysWhy()
    {
        _api.SaveError = new ApiError(HttpStatusCode.Forbidden, null, new Dictionary<string, System.Text.Json.JsonElement>());
        var cut = RenderCard();

        cut.Find(".add-alert").Click();
        cut.Find(".alert-form input").Change("Asma");
        cut.Find(".alert-form").Submit();

        Assert.Equal("Tu rol no permite hacer este cambio.", cut.Find("[role=alert]").TextContent);
        Assert.Equal(0, _changes);
    }

    [Fact]
    public void WithoutPermission_NoAddOrDeactivateButtons()
    {
        _api.Alerts.Add(FakeMedicalRecordsApi.Alert("Asma", AlertSeverities.Caution));

        var cut = RenderCard(canAdd: false, canDeactivate: false);

        Assert.Empty(cut.FindAll(".add-alert"));
        Assert.Empty(cut.FindAll(".deactivate"));
    }

    [Fact]
    public void Deactivate_NeedsAReason()
    {
        var alert = FakeMedicalRecordsApi.Alert("Anticoagulantes", AlertSeverities.Caution);
        _api.Alerts.Add(alert);
        var cut = RenderCard(canDeactivate: true);

        cut.Find(".deactivate").Click();
        cut.Find(".deactivate-form").Submit();

        Assert.Contains("Escribe el motivo.", cut.Markup, StringComparison.Ordinal);
        Assert.Null(_api.LastDeactivation);

        cut.Find(".deactivate-form input").Change("Suspendió la warfarina");
        cut.Find(".deactivate-form").Submit();

        Assert.Equal((alert.Id, "Suspendió la warfarina"), _api.LastDeactivation);
        Assert.Equal(1, _changes);
    }

    [Fact]
    public void InactiveAlerts_AreHiddenUntilAsked()
    {
        _api.Alerts.Add(FakeMedicalRecordsApi.Alert("Embarazo", AlertSeverities.Caution, active: false));

        var cut = RenderCard();

        Assert.Contains("Sin alertas médicas activas.", cut.Markup, StringComparison.Ordinal);
        cut.Find(".toggle-inactive").Click();
        Assert.Equal("Desactivada 1 oct 2026 · Dr. Carlos Méndez: Ya no aplica", cut.Find(".inactive .alert-meta").TextContent);
    }
}
