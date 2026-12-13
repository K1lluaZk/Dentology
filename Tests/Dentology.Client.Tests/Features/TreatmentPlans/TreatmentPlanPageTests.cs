using System.Net;
using Bunit;
using Dentology.Client.Features.Clinical;
using Dentology.Client.Features.Patients;
using Dentology.Client.Features.Schedule;
using Dentology.Client.Features.TreatmentPlans;
using Dentology.Client.Shared;
using Dentology.Client.Tests.Features.Clinical;
using Dentology.Client.Tests.Features.Patients;
using Dentology.Client.Tests.Features.Schedule;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Contracts.Dtos.Treatment;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.TreatmentPlans;

/// <summary>Camila Vargas (HC-0184) has caries on 16 (MO) and a tooth 48 to extract on her odontogram.</summary>
public class TreatmentPlanPageTests : SpanishTestContext
{
    private static readonly Guid Patient = FakeTreatmentPlansApi.PatientId;

    private readonly ProcedureDto _resin = FakeClinicalApi.Filling with { SuggestedFor = [ToothConditionNames.Caries], BranchPrices = [] };
    private readonly ProcedureDto _extraction = FakeClinicalApi.Extraction with { SuggestedFor = [ToothConditionNames.Extraction] };
    private readonly ProcedureDto _cleaning = FakeClinicalApi.Cleaning;
    private readonly FakeClinicalApi _clinical = new();
    private readonly FakeOdontogramApi _odontogram = new();
    private readonly FakePatientsApi _patients = new();
    private readonly FakeTreatmentPlansApi _api;

    public TreatmentPlanPageTests()
    {
        _clinical.Procedures.Clear();
        _clinical.Procedures.AddRange([_cleaning, _resin, _extraction]);
        _api = new FakeTreatmentPlansApi(_clinical.Procedures);
        _odontogram.Seed(
            new DateTime(2026, 12, 1, 15, 0, 0, DateTimeKind.Utc),
            Dentitions.Permanent,
            new ToothMarkDto(16, "MO", ToothConditionNames.Caries, MarkStatuses.Finding, null),
            new ToothMarkDto(48, null, ToothConditionNames.Extraction, MarkStatuses.Finding, "Cordal"),
            new ToothMarkDto(26, "O", ToothConditionNames.Filling, MarkStatuses.Done, null));
        _patients.Records[Patient] = new PatientDto(
            Patient, "HC-0184", "Camila", "Vargas", "Camila Vargas", null, new DateOnly(1992, 3, 14), 34, "Female", null, null, null, null, null, DateTime.UtcNow);
        Services.AddSingleton<ITreatmentPlansApi>(_api);
        Services.AddSingleton<IClinicalApi>(_clinical);
        Services.AddSingleton<IOdontogramApi>(_odontogram);
        Services.AddSingleton<IPatientsApi>(_patients);
        Services.AddSingleton<ISchedulingApi>(new FakeSchedulingApi());
        JSInterop.SetupVoid(BrowserFiles.SaveFunction, _ => true);
    }

    private IRenderedComponent<TreatmentPlanPage> RenderAs(string role, Guid? planId = null)
    {
        AddAuthorization().SetAuthorized("Usuario").SetRoles(role);
        return Render<TreatmentPlanPage>(p => p.Add(x => x.PatientId, Patient).Add(x => x.PlanId, planId));
    }

    private static void Click(IRenderedComponent<TreatmentPlanPage> cut, string text)
        => cut.InvokeAsync(() => cut.FindAll("button").First(b => b.TextContent.Trim() == text).Click());

    private TreatmentPlanDto SeedPlan(string status = TreatmentPlanStatuses.Draft)
        => _api.Seed(
            new SaveTreatmentPlanRequest
            {
                Title = "Rehabilitación",
                Phases =
                [
                    new TreatmentPhaseRequest { Name = "Urgencia", Items = [new TreatmentPlanItemRequest { ProcedureId = _extraction.Id, Tooth = 48 }] },
                    new TreatmentPhaseRequest { Items = [new TreatmentPlanItemRequest { ProcedureId = _resin.Id, Tooth = 16, Surfaces = "MO" }] },
                ],
            },
            status);

    [Fact]
    public void Dentist_BuildsAPlanFromFindings_InOneClickEach()
    {
        var cut = RenderAs(Roles.Dentist);

        Assert.Equal("Nuevo plan de tratamiento", cut.Find("h1").TextContent);
        var findings = cut.FindAll(".finding");
        Assert.Equal(2, findings.Count);
        cut.InvokeAsync(() => cut.Find(".finding[data-tooth='16'] button.suggest").Click());
        cut.InvokeAsync(() => cut.Find(".finding[data-tooth='48'] button.suggest").Click());

        Assert.Equal(2, cut.FindAll(".finding.covered").Count);
        var rows = cut.FindAll("table.items tbody tr").Select(r => r.TextContent).ToList();
        Assert.Contains("16 · MO", rows[0], StringComparison.Ordinal);
        Assert.Contains("RD$ 3,600.00", rows[0], StringComparison.Ordinal);
        Assert.Contains("Cordal", rows[1], StringComparison.Ordinal);
        Assert.Equal("RD$ 6,100.00", cut.Find(".plan-totals .total").TextContent);
    }

    [Fact]
    public void SavingANewPlan_CreatesItAndOpensIt()
    {
        var cut = RenderAs(Roles.Dentist);
        cut.InvokeAsync(() => cut.Find(".plan-title-field input").Change("Rehabilitación"));
        cut.InvokeAsync(() => cut.Find(".finding[data-tooth='16'] button.suggest").Click());

        Click(cut, "Guardar plan");

        var request = Assert.Single(_api.Saves);
        Assert.Equal((0, "Rehabilitación", FakeSchedulingApi.BranchId), (request.BaseVersion, request.Title, request.BranchId!.Value));
        Assert.Equal((16, "MO"), (request.Phases[0].Items[0].Tooth, request.Phases[0].Items[0].Surfaces));
        var plan = Assert.Single(_api.Plans.Values);
        Assert.EndsWith($"pacientes/{Patient}/planes/{plan.Id}", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        Assert.Equal("Plan PT-00001 guardado.", cut.Find(".alert-success").TextContent);
        Assert.Equal("Plan PT-00001", cut.Find("h1").TextContent);
    }

    [Fact]
    public void AFindingWithoutWhatTheProcedureNeeds_OpensTheFormPrefilled()
    {
        _odontogram.Seed(DateTime.UtcNow, Dentitions.Permanent, new ToothMarkDto(21, null, ToothConditionNames.Caries, MarkStatuses.Finding, null));
        _odontogram.Versions[^1] = _odontogram.Versions[^1] with { Marks = [new ToothMarkDto(21, null, ToothConditionNames.Fracture, MarkStatuses.Finding, null)] };
        _clinical.Procedures[1] = _resin with { SuggestedFor = [ToothConditionNames.Fracture] };
        var cut = RenderAs(Roles.Dentist);

        cut.InvokeAsync(() => cut.Find(".finding[data-tooth='21'] button.suggest").Click());

        Assert.Empty(cut.FindAll("table.items"));
        Assert.Equal("21", cut.Find(".add-item input.tooth").GetAttribute("value"));
        Assert.Equal(_resin.Id.ToString(), cut.Find(".add-item select.pick").GetAttribute("value"));
        cut.InvokeAsync(() => cut.FindAll(".add-item .surface input")[0].Change(true));
        cut.InvokeAsync(() => cut.Find(".add-item").Submit());
        Assert.Contains("21 · M", cut.Find("table.items").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void AddForm_ExplainsWhatIsMissing()
    {
        var cut = RenderAs(Roles.Dentist);
        Click(cut, "+ Agregar procedimiento");
        cut.InvokeAsync(() => cut.Find(".add-item select.pick").Change(_extraction.Id.ToString()));

        cut.InvokeAsync(() => cut.Find(".add-item").Submit());

        Assert.Equal("Este procedimiento se cobra por pieza: indica la pieza.", cut.Find(".add-item [role=alert]").TextContent);
    }

    [Fact]
    public void Phases_AreNamedAndItemsMoveBetweenThem()
    {
        SeedPlan();
        var plan = _api.Plans.Values.Single();
        var cut = RenderAs(Roles.Dentist, plan.Id);

        Assert.Equal(2, cut.FindAll("section.phase").Count);
        Assert.True(cut.Find("button.save").HasAttribute("disabled"));
        cut.InvokeAsync(() => cut.FindAll("select.move")[1].Change("0"));
        Assert.Equal(2, cut.FindAll("section.phase")[0].QuerySelectorAll("tbody tr").Length);
        cut.InvokeAsync(() => cut.Find("button.remove-phase").Click());
        Assert.Single(cut.FindAll("section.phase"));

        Click(cut, "Guardar plan");

        var request = _api.Saves.Single();
        Assert.Equal(1, request.BaseVersion);
        Assert.Equal(("Urgencia", 2), (request.Phases.Single().Name, request.Phases.Single().Items.Count));
    }

    [Fact]
    public void Receptionist_RecordsAPartialApproval_AfterConfirming()
    {
        var plan = SeedPlan();
        var cut = RenderAs(Roles.Receptionist, plan.Id);

        Assert.Empty(cut.FindAll("button.save"));
        Assert.Empty(cut.FindAll(".findings"));
        Assert.Empty(cut.FindAll(".cancel-card"));
        Assert.Equal("Aprueba todo", cut.Find("button.approve").TextContent.Trim());
        cut.InvokeAsync(() => cut.FindAll(".approve-items input")[1].Change(false));
        Assert.Equal("Aprueba 1 de 2", cut.Find("button.approve").TextContent.Trim());
        Assert.Equal("1 de 2 procedimientos · RD$ 2,500.00", cut.Find(".chosen-total").TextContent);
        cut.InvokeAsync(() => cut.Find(".decision-note textarea").Change("La fase 2 la decide en enero"));
        cut.InvokeAsync(() => cut.Find("button.approve").Click());
        Assert.Empty(_api.Approvals);

        cut.InvokeAsync(() => cut.Find("button.confirm-yes").Click());

        var approval = Assert.Single(_api.Approvals);
        Assert.Equal((1, "La fase 2 la decide en enero"), (approval.Version, approval.Note));
        Assert.Equal([plan.Items[0].Id], approval.ItemIds);
        Assert.Equal("Aprobado en parte", cut.Find(".plan-status .status-badge").TextContent);
        Assert.Equal("Se registró la aprobación de una parte del plan.", cut.Find(".alert-success").TextContent);
        Assert.Contains("No aprobado", cut.FindAll("table.items tbody tr")[1].TextContent, StringComparison.Ordinal);
        Assert.Equal("RD$ 2,500.00", cut.Find(".plan-totals .approved strong").TextContent);
        Assert.Empty(cut.FindAll(".present-card"));
    }

    [Fact]
    public void ThePatientCanDeclineThePlan()
    {
        var plan = SeedPlan();
        var cut = RenderAs(Roles.Admin, plan.Id);

        cut.InvokeAsync(() => cut.Find("button.reject").Click());
        cut.InvokeAsync(() => cut.Find("button.confirm-yes").Click());

        Assert.Single(_api.Rejections);
        Assert.Equal("No aprobado", cut.Find(".plan-status .status-badge").TextContent);
    }

    [Fact]
    public void UnsavedChanges_AreSavedBeforePresenting()
    {
        var plan = SeedPlan();
        var cut = RenderAs(Roles.Dentist, plan.Id);

        cut.InvokeAsync(() => cut.Find(".plan-title-field input").Change("Otro"));

        Assert.Equal("Guarda los cambios del plan antes de presentarlo.", cut.Find(".present-card p").TextContent);
    }

    [Fact]
    public void Dentist_CancelsWithAReason()
    {
        var plan = SeedPlan(TreatmentPlanStatuses.Approved);
        var cut = RenderAs(Roles.Dentist, plan.Id);
        Assert.Empty(cut.FindAll("button.save"));
        Assert.Empty(cut.FindAll(".present-card"));

        cut.InvokeAsync(() => cut.Find("button.cancel-plan").Click());
        Assert.True(cut.Find("button.confirm-cancel").HasAttribute("disabled"));
        cut.InvokeAsync(() => cut.Find("textarea.cancel-reason").Input("Lo reemplaza PT-00002"));
        cut.InvokeAsync(() => cut.Find("button.confirm-cancel").Click());

        Assert.Equal("Lo reemplaza PT-00002", Assert.Single(_api.Cancels).Reason);
        Assert.Equal("Anulado", cut.Find(".plan-status .status-badge").TextContent);
        Assert.Empty(cut.FindAll(".cancel-card"));
    }

    [Fact]
    public void Assistant_OnlyReads()
    {
        var plan = SeedPlan();
        var cut = RenderAs(Roles.Assistant, plan.Id);

        Assert.Empty(cut.FindAll("button.save"));
        Assert.Empty(cut.FindAll(".present-card"));
        Assert.Empty(cut.FindAll(".cancel-card"));
        Assert.Empty(cut.FindAll("input.phase-name"));
        Assert.Equal("Fase 1 · Urgencia", cut.Find("section.phase h3").TextContent);
        Assert.Equal("Rehabilitación", cut.Find(".plan-title-text").TextContent);
    }

    [Fact]
    public void AStaleScreen_OffersToReload()
    {
        var plan = SeedPlan();
        var cut = RenderAs(Roles.Receptionist, plan.Id);
        _api.Error = FakeClinicalApi.Problem(HttpStatusCode.Conflict, TreatmentPlanErrorCodes.Outdated);

        cut.InvokeAsync(() => cut.Find("button.approve").Click());
        cut.InvokeAsync(() => cut.Find("button.confirm-yes").Click());

        Assert.StartsWith("Otra persona cambió este plan", cut.Find(".alert-error").TextContent.Trim(), StringComparison.Ordinal);
        Click(cut, "Cargar la versión más reciente");
        Assert.Empty(cut.FindAll(".alert-error"));
    }

    [Fact]
    public void Quote_DownloadsThePdf()
    {
        var plan = SeedPlan();
        var cut = RenderAs(Roles.Receptionist, plan.Id);

        Click(cut, "Descargar presupuesto");

        Assert.Equal([plan.Id], _api.Quotes);
        Assert.Equal("presupuesto-PT-00001.pdf", JSInterop.VerifyInvoke(BrowserFiles.SaveFunction).Arguments[0]);
    }

    [Fact]
    public void UnknownPlan_SaysSo()
    {
        var cut = RenderAs(Roles.Dentist, Guid.NewGuid());

        Assert.Equal("Ese plan de tratamiento no existe.", cut.Find(".alert-error").TextContent);
    }

    [Fact]
    public void AnApprovedPlan_ShowsItsProgress_AndWhenEachItemWasDone()
    {
        var plan = SeedPlan();
        _api.Approve(plan.Id, [.. plan.Items.Select(i => i.Id)]);
        _api.MarkDone(plan.Id, plan.Items[0].Id);

        var cut = RenderAs(Roles.Receptionist, plan.Id);

        Assert.Equal("1 de 2 realizados · 50%", cut.Find(".plan-status .progress-text").TextContent);
        Assert.Equal("50", cut.Find(".plan-status [role=progressbar]").GetAttribute("aria-valuenow"));
        var done = cut.Find(".item-status.done");
        Assert.Equal("Realizado", done.TextContent);
        Assert.Equal("20 dic 2026", cut.Find(".done-on").TextContent);
        Assert.Contains("RD$ 2,500.00", cut.Find(".plan-totals .done-total").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void AFinishedPlan_IsCompleted()
    {
        var plan = SeedPlan();
        _api.Approve(plan.Id, [plan.Items[1].Id]);
        _api.MarkDone(plan.Id, plan.Items[1].Id);

        var cut = RenderAs(Roles.Dentist, plan.Id);

        Assert.Equal("Completado", cut.Find(".plan-status .status-badge").TextContent);
        Assert.Contains("Completado el 20 dic 2026", cut.Find(".plan-status").TextContent, StringComparison.Ordinal);
        Assert.Equal("1 de 1 realizados · 100%", cut.Find(".progress-text").TextContent);
        Assert.Empty(cut.FindAll(".present-card"));
        Assert.Empty(cut.FindAll(".cancel-card"));
    }

    [Fact]
    public void ADraft_HasNoProgressYet()
    {
        var plan = SeedPlan();

        var cut = RenderAs(Roles.Dentist, plan.Id);

        Assert.Empty(cut.FindAll(".plan-progress"));
    }
}
