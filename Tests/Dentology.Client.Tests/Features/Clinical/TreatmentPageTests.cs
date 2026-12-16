using System.Net;
using System.Security.Claims;
using Bunit;
using Dentology.Client.Features.Clinical;
using Dentology.Client.Features.Patients;
using Dentology.Client.Features.Schedule;
using Dentology.Client.Features.TreatmentPlans;
using Dentology.Client.Tests.Features.Patients;
using Dentology.Client.Tests.Features.Schedule;
using Dentology.Client.Tests.Features.TreatmentPlans;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Contracts.Dtos.Treatment;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Clinical;

/// <summary>Camila is in treatment with Dra. Ana Gómez in Sillón 02 since 10:02; the branch's clock reads 10:20.</summary>
public class TreatmentPageTests : SpanishTestContext
{
    private readonly FakeSchedulingApi _scheduling = new();
    private readonly FakeClinicalApi _clinical = new();
    private readonly FakeMedicalRecordsApi _records = new();
    private readonly FakePatientsApi _patients = new();
    private readonly FakeTreatmentPlansApi _plans = new([FakeClinicalApi.Filling, FakeClinicalApi.Extraction, FakeClinicalApi.Cleaning]);
    private readonly FrozenClock _clock = new();
    private readonly AppointmentDto _camila;

    public TreatmentPageTests()
    {
        _camila = FakeSchedulingApi.Appointment("Camila Vargas", FakeSchedulingApi.Ana, FakeSchedulingApi.Chair2, 10, 60, "InTreatment") with
        {
            PatientRecordNumber = "HC-0184",
            TreatmentStartedAt = FakeSchedulingApi.At(10, 2),
        };
        _scheduling.Agenda = FakeSchedulingApi.Day([_camila], []);
        _clinical.Note = FakeClinicalApi.EmptyDraft(_camila.Id, _camila.PatientId, FakeSchedulingApi.Ana, FakeSchedulingApi.At(10, 20));
        _records.Alerts.Add(FakeMedicalRecordsApi.Alert("Alergia a la penicilina", AlertSeverities.Severe));
        _patients.Records[_camila.PatientId] = new PatientDto(
            _camila.PatientId, "HC-0184", "Camila", "Vargas", "Camila Vargas", null, new DateOnly(1992, 3, 14), 34, "Female", null, null, null, null,
            new PatientInsuranceDto(Guid.NewGuid(), "ARS Demo Plus", null, DateTime.UtcNow), DateTime.UtcNow);
        Services.AddSingleton<ISchedulingApi>(_scheduling);
        Services.AddSingleton<IClinicalApi>(_clinical);
        Services.AddSingleton<IMedicalRecordsApi>(_records);
        Services.AddSingleton<IPatientsApi>(_patients);
        Services.AddSingleton<ITreatmentPlansApi>(_plans);
        Services.AddSingleton<TimeProvider>(_clock);
    }

    /// <summary>
    /// PT-00001: resin 16 MO, extraction 48 and 38 approved (48 already done), cleaning declined. Returns the plan with
    /// the items registered in the clinical fake so that saving copies them.
    /// </summary>
    private TreatmentPlanDto ApprovedPlan()
    {
        var plan = _plans.Seed(new SaveTreatmentPlanRequest
        {
            Title = "Rehabilitación",
            Phases =
            [
                new TreatmentPhaseRequest
                {
                    Items =
                    [
                        new TreatmentPlanItemRequest { ProcedureId = FakeClinicalApi.Filling.Id, Tooth = 16, Surfaces = "MO" },
                        new TreatmentPlanItemRequest { ProcedureId = FakeClinicalApi.Extraction.Id, Tooth = 48 },
                    ],
                },
                new TreatmentPhaseRequest
                {
                    Items =
                    [
                        new TreatmentPlanItemRequest { ProcedureId = FakeClinicalApi.Extraction.Id, Tooth = 38 },
                        new TreatmentPlanItemRequest { ProcedureId = FakeClinicalApi.Cleaning.Id },
                    ],
                },
            ],
        });
        _plans.Approve(plan.Id, plan.Items.Take(3).Select(i => i.Id));
        plan = _plans.MarkDone(plan.Id, plan.Items[1].Id);
        foreach (var item in plan.Items)
        {
            _clinical.PlanItems[item.Id] = (plan.Number, item);
        }

        return plan;
    }

    private IRenderedComponent<TreatmentPage> RenderAs(string role, Guid? userId = null)
    {
        var auth = AddAuthorization();
        auth.SetAuthorized("Usuario").SetRoles(role);
        if (userId is { } id)
        {
            auth.SetClaims(new Claim("sub", id.ToString()));
        }

        return Render<TreatmentPage>(p => p.Add(x => x.AppointmentId, _camila.Id));
    }

    private IRenderedComponent<TreatmentPage> RenderAsAna() => RenderAs(Roles.Dentist, FakeSchedulingApi.Ana);

    private static void Click(IRenderedComponent<TreatmentPage> cut, string text)
        => cut.InvokeAsync(() => cut.FindAll("button").First(b => b.TextContent.Trim() == text).Click());

    private static void AddResin(IRenderedComponent<TreatmentPage> cut, string tooth = "46")
    {
        Click(cut, "+ Agregar procedimiento");
        cut.InvokeAsync(() => cut.Find(".add-line select").Change(FakeClinicalApi.Resin.Id.ToString()));
        cut.InvokeAsync(() => cut.Find(".add-line input.short").Change(tooth));
        cut.InvokeAsync(() => cut.Find(".add-line").Submit());
    }

    private static void WriteTreatment(IRenderedComponent<TreatmentPage> cut, string text)
        => cut.InvokeAsync(() => cut.FindAll("textarea")[2].Input(text));

    [Fact]
    public void Dentist_SeesTheVisit_AlertsAndChairTime()
    {
        var cut = RenderAsAna();

        Assert.Equal("CONSULTORIO · SILLÓN 02", cut.Find(".eyebrow").TextContent.Trim());
        Assert.Contains("Alergia a la penicilina", cut.Find(".medical-banner").TextContent, StringComparison.Ordinal);
        Assert.Equal("Borrador sin guardar", cut.Find(".note-state").TextContent);
        Assert.Equal(3, cut.FindAll("textarea").Count);
        Assert.Equal("18:00", cut.Find(".timer-value").TextContent);
        Assert.Equal("Inicio de atención: 10:02", cut.Find(".timer-hint").TextContent);
        var side = cut.Find(".treatment-side").TextContent;
        Assert.Contains("PACIENTE HC-0184", side, StringComparison.Ordinal);
        Assert.Contains("34 años", side, StringComparison.Ordinal);
        Assert.Contains("ARS Demo Plus", side, StringComparison.Ordinal);
        Assert.Contains("Disponibles después de cerrar la nota", side, StringComparison.Ordinal);
    }

    [Fact]
    public void OdontogramLink_CarriesTheVisit()
    {
        var cut = RenderAsAna();

        Assert.Equal($"pacientes/{_camila.PatientId}/odontograma?cita={_camila.Id}", cut.Find("a.odontogram-link").GetAttribute("href"));
    }

    [Fact]
    public void ChairTime_Runs_OnTheBranchClock()
    {
        var cut = RenderAsAna();

        _clock.Advance(TimeSpan.FromMinutes(45) + TimeSpan.FromSeconds(7));

        cut.WaitForAssertion(() => Assert.Equal("1:03:07", cut.Find(".timer-value").TextContent));
    }

    [Fact]
    public void AddingAProcedure_ThenSaving_SendsTheLines()
    {
        var cut = RenderAsAna();

        AddResin(cut);
        cut.InvokeAsync(() => cut.FindAll("textarea")[0].Input("Molestia al masticar"));

        Assert.Equal("Cambios sin guardar", cut.Find(".note-state").TextContent);
        var row = Assert.Single(cut.FindAll(".lines tbody tr"));
        Assert.Contains("Restauración con resina", row.TextContent, StringComparison.Ordinal);
        Assert.Contains("46", row.TextContent, StringComparison.Ordinal);
        Assert.Contains("✓ Realizado", row.TextContent, StringComparison.Ordinal);

        Click(cut, "Guardar borrador");

        var saved = Assert.Single(_clinical.Saves);
        Assert.Equal(0, saved.BaseVersion);
        Assert.Equal("Molestia al masticar", saved.Reason);
        Assert.Null(saved.TreatmentDone);
        var line = Assert.Single(saved.Procedures);
        Assert.Equal((FakeClinicalApi.Resin.Id, 46, 1), (line.ProcedureId, line.Tooth, line.Quantity));
        Assert.Equal("Borrador · guardado 10:20", cut.Find(".note-state").TextContent);
        Assert.Equal("Borrador guardado.", cut.Find(".alert-success").TextContent);
    }

    [Fact]
    public void OnlyActiveProcedures_AreOffered()
    {
        var cut = RenderAsAna();

        Click(cut, "+ Agregar procedimiento");

        var options = cut.FindAll(".add-line option").Select(o => o.TextContent).ToList();
        Assert.Equal(["Elige un procedimiento", "PRO-01 · Limpieza y profilaxis", "RES-01 · Restauración con resina"], options);
        Assert.Equal(["Prevención", "Restauradora"], cut.FindAll(".add-line optgroup").Select(g => g.GetAttribute("label")));
    }

    [Fact]
    public void PerSurfaceProcedure_NeedsToothAndSurfaces_AndSendsTheLetters()
    {
        _clinical.WithChargeUnits();
        var cut = RenderAsAna();
        Click(cut, "+ Agregar procedimiento");
        cut.InvokeAsync(() => cut.Find(".add-line select").Change(FakeClinicalApi.Filling.Id.ToString()));

        Assert.Empty(cut.FindAll(".add-line input[type=number]"));
        Assert.Contains("se cobra cada superficie", cut.Find(".add-line").TextContent, StringComparison.Ordinal);
        cut.InvokeAsync(() => cut.Find(".add-line").Submit());
        Assert.Contains("Este procedimiento se cobra por pieza", cut.Find(".add-line").TextContent, StringComparison.Ordinal);
        Assert.Contains("Marca al menos una superficie.", cut.Find(".add-line").TextContent, StringComparison.Ordinal);

        cut.InvokeAsync(() => cut.Find(".add-line input.short").Change("46"));
        foreach (var letter in new[] { "D", "M", "O" })
        {
            var box = cut.FindAll(".surface").Single(l => l.QuerySelector("b")!.TextContent == letter).QuerySelector("input")!;
            cut.InvokeAsync(() => box.Change(true));
        }

        cut.InvokeAsync(() => cut.Find(".add-line").Submit());

        var row = Assert.Single(cut.FindAll(".lines tbody tr"));
        Assert.Contains("46 · MOD", row.TextContent, StringComparison.Ordinal);
        Assert.Equal("3", row.QuerySelectorAll("td")[1].TextContent);
        Click(cut, "Guardar borrador");
        var line = Assert.Single(Assert.Single(_clinical.Saves).Procedures);
        Assert.Equal((46, "MOD", 1), (line.Tooth, line.Surfaces, line.Quantity));
    }

    [Fact]
    public void UncheckingASurface_TakesItOut()
    {
        _clinical.WithChargeUnits();
        var cut = RenderAsAna();
        Click(cut, "+ Agregar procedimiento");
        cut.InvokeAsync(() => cut.Find(".add-line select").Change(FakeClinicalApi.Filling.Id.ToString()));
        cut.InvokeAsync(() => cut.Find(".add-line input.short").Change("36"));
        IEnumerable<AngleSharp.Dom.IElement> Box(string letter) => cut.FindAll(".surface").Where(l => l.QuerySelector("b")!.TextContent == letter).Select(l => l.QuerySelector("input")!);

        cut.InvokeAsync(() => Box("O").Single().Change(true));
        cut.InvokeAsync(() => Box("D").Single().Change(true));
        cut.InvokeAsync(() => Box("O").Single().Change(false));
        cut.InvokeAsync(() => cut.Find(".add-line").Submit());

        Assert.Contains("36 · D", Assert.Single(cut.FindAll(".lines tbody tr")).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void PerToothProcedure_NeedsATooth_AndHasNoQuantity()
    {
        _clinical.WithChargeUnits();
        var cut = RenderAsAna();
        Click(cut, "+ Agregar procedimiento");
        cut.InvokeAsync(() => cut.Find(".add-line select").Change(FakeClinicalApi.Extraction.Id.ToString()));

        Assert.Empty(cut.FindAll(".add-line input[type=number]"));
        Assert.Empty(cut.FindAll(".surface"));
        cut.InvokeAsync(() => cut.Find(".add-line").Submit());
        Assert.Contains("Este procedimiento se cobra por pieza", cut.Find(".add-line").TextContent, StringComparison.Ordinal);

        cut.InvokeAsync(() => cut.Find(".add-line input.short").Change("48"));
        cut.InvokeAsync(() => cut.Find(".add-line").Submit());
        Click(cut, "Guardar borrador");

        var line = Assert.Single(Assert.Single(_clinical.Saves).Procedures);
        Assert.Equal((48, null, 1), (line.Tooth, line.Surfaces, line.Quantity));
    }

    [Fact]
    public void ASavedPerSurfaceLine_IsResentAsOneToothWithItsLetters()
    {
        _clinical.WithChargeUnits();
        _clinical.Note = _clinical.Note! with
        {
            Id = Guid.NewGuid(),
            Version = 1,
            Procedures = [new NoteProcedureDto(FakeClinicalApi.Filling.Id, "RES-02", "Resina por superficie", 46, "MO", 2, 1800m, 3600m)],
        };
        var cut = RenderAsAna();

        Assert.Contains("46 · MO", Assert.Single(cut.FindAll(".lines tbody tr")).TextContent, StringComparison.Ordinal);
        cut.InvokeAsync(() => cut.FindAll("textarea")[0].Input("Control"));
        Click(cut, "Guardar borrador");

        var line = Assert.Single(Assert.Single(_clinical.Saves).Procedures);
        Assert.Equal((46, "MO", 1), (line.Tooth, line.Surfaces, line.Quantity));
    }

    [Theory]
    [InlineData("19")]
    [InlineData("90")]
    [InlineData("pieza")]
    public void AnInvalidTooth_IsRefused(string tooth)
    {
        var cut = RenderAsAna();

        AddResin(cut, tooth);

        Assert.Contains("número de pieza FDI válido", cut.Find(".add-line").TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".lines tbody tr"));
    }

    [Fact]
    public void AddingWithoutPickingAProcedure_IsRefused()
    {
        var cut = RenderAsAna();

        Click(cut, "+ Agregar procedimiento");
        cut.InvokeAsync(() => cut.Find(".add-line").Submit());

        Assert.Contains("Elige un procedimiento.", cut.Find(".add-line").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void RemovingALine_IsSavedAsAnEmptyList()
    {
        _clinical.Note = _clinical.Note! with
        {
            Id = Guid.NewGuid(),
            Version = 3,
            SavedAt = FakeSchedulingApi.At(10, 17),
            Procedures = [new NoteProcedureDto(FakeClinicalApi.Resin.Id, "RES-01", "Restauración con resina", 46, null, 1, 3500m, 3500m)],
        };
        var cut = RenderAsAna();
        Assert.Equal("Borrador · guardado 10:17", cut.Find(".note-state").TextContent);
        Assert.True(cut.Find(".no-charge input").HasAttribute("disabled"));

        Click(cut, "Quitar");
        Click(cut, "Guardar borrador");

        var saved = Assert.Single(_clinical.Saves);
        Assert.Equal(3, saved.BaseVersion);
        Assert.Empty(saved.Procedures);
    }

    [Fact]
    public void Closing_WithoutTheTreatment_IsRefusedHere()
    {
        var cut = RenderAsAna();

        AddResin(cut);
        Click(cut, "Cerrar nota");

        Assert.Equal("Escribe la evolución / tratamiento realizado antes de cerrar.", cut.Find(".alert-error").TextContent.Trim());
        Assert.Empty(_clinical.Saves);
        Assert.Empty(_clinical.Closes);
    }

    [Fact]
    public void Closing_WithoutProceduresOrNoCharge_IsRefusedHere()
    {
        var cut = RenderAsAna();

        WriteTreatment(cut, "Revisión");
        Click(cut, "Cerrar nota");

        Assert.Equal("Agrega al menos un procedimiento o marca la nota como sin cargo.", cut.Find(".alert-error").TextContent.Trim());
        Assert.Empty(_clinical.Closes);
    }

    [Fact]
    public void Closing_SavesTheDraft_AsksToConfirm_ThenSendsToBilling()
    {
        var cut = RenderAsAna();
        WriteTreatment(cut, "Revisión de cortesía");
        cut.InvokeAsync(() => cut.Find(".no-charge input").Change(true));

        Click(cut, "Cerrar nota");
        Assert.Contains("Después solo podrás añadir adendas", cut.Find(".confirm").TextContent, StringComparison.Ordinal);
        Assert.Empty(_clinical.Closes);
        Click(cut, "Sí, cerrar nota");

        var saved = Assert.Single(_clinical.Saves);
        Assert.True(saved.NoCharge);
        Assert.Equal(1, Assert.Single(_clinical.Closes).Version);
        Assert.Equal("Nota cerrada. La cita pasó a Por cobrar.", cut.Find(".alert-success").TextContent);
        Assert.Equal("Por cobrar", cut.Find(".treatment-side .status-badge").TextContent);
        Assert.Equal("Cerrada · 10:20", cut.Find(".note-state").TextContent);
        Assert.Empty(cut.FindAll("textarea"));
        Assert.Empty(cut.FindAll(".timer-value"));
        Assert.Contains("Revisión de cortesía", cut.Find(".note-text").TextContent, StringComparison.Ordinal);
        Assert.Single(cut.FindAll("button"), b => b.TextContent == "+ Agregar adenda");
    }

    [Fact]
    public void AStaleVersion_SaysSo_AndOffersToReload()
    {
        var cut = RenderAsAna();
        _clinical.Error = FakeClinicalApi.Problem(HttpStatusCode.Conflict, "clinical_note_outdated");

        WriteTreatment(cut, "Algo");
        Click(cut, "Guardar borrador");

        var alert = cut.Find(".alert-error");
        Assert.Contains("La nota cambió en otra pestaña", alert.TextContent, StringComparison.Ordinal);
        _clinical.Error = null;
        _clinical.Note = _clinical.Note! with { Id = Guid.NewGuid(), Version = 2, TreatmentDone = "Guardado en otra pestaña" };
        Click(cut, "Recargar");

        Assert.Equal("Guardado en otra pestaña", cut.FindAll("textarea")[2].GetAttribute("value"));
        Assert.Empty(cut.FindAll(".alert-error"));
    }

    [Fact]
    public void ExitWithoutClosing_SavesTheDraft_AndGoesBackToTheList()
    {
        var cut = RenderAsAna();
        var navigation = Services.GetRequiredService<NavigationManager>();

        WriteTreatment(cut, "Pendiente de terminar");
        Click(cut, "← Salir sin cerrar");

        Assert.Equal("Pendiente de terminar", Assert.Single(_clinical.Saves).TreatmentDone);
        Assert.EndsWith("/atencion", navigation.Uri, StringComparison.Ordinal);
        Assert.Empty(_clinical.Closes);
    }

    [Fact]
    public void TheAdmin_CanWriteAnyDentistsNote()
    {
        var cut = RenderAs(Roles.Admin, Guid.NewGuid());

        Assert.NotEmpty(cut.FindAll("textarea"));
        Assert.DoesNotContain("Solo lectura", cut.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Roles.Assistant)]
    public void OtherClinicalRoles_ReadOnly(string role)
    {
        _clinical.Note = _clinical.Note! with { Id = Guid.NewGuid(), Version = 1, TreatmentDone = "Resina en 46" };

        var cut = RenderAs(role, Guid.NewGuid());

        Assert.Empty(cut.FindAll("textarea"));
        Assert.Contains("Solo lectura", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Resina en 46", cut.Find(".note-text").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent is "Cerrar nota" or "Guardar borrador" or "+ Agregar procedimiento");
        Assert.Single(cut.FindAll("a[href='atencion']"));
    }

    [Fact]
    public void AnotherDentist_ReadOnly()
    {
        var cut = RenderAs(Roles.Dentist, FakeSchedulingApi.Carlos);

        Assert.Empty(cut.FindAll("textarea"));
        Assert.Contains("Solo lectura", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ClosedNote_TakesAddendaOnly()
    {
        _scheduling.Agenda = FakeSchedulingApi.Day([_camila with { Status = "PendingPayment" }], []);
        _clinical.Note = _clinical.Note! with
        {
            Id = Guid.NewGuid(),
            Status = "Closed",
            Version = 2,
            TreatmentDone = "Resina en 46",
            ClosedAt = FakeSchedulingApi.At(10, 40),
            Procedures = [new NoteProcedureDto(FakeClinicalApi.Resin.Id, "RES-01", "Restauración con resina", 46, null, 1, 3500m, 3500m)],
        };
        var cut = RenderAsAna();
        Assert.Empty(cut.FindAll("textarea"));
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent == "Quitar");

        Click(cut, "+ Agregar adenda");
        cut.InvokeAsync(() => cut.Find(".addendum-form").Submit());
        Assert.Contains("Escribe el texto de la adenda.", cut.Find(".addendum-form").TextContent, StringComparison.Ordinal);
        cut.InvokeAsync(() => cut.Find(".addendum-form textarea").Change("La pieza era la 47."));
        cut.InvokeAsync(() => cut.Find(".addendum-form").Submit());

        Assert.Equal("La pieza era la 47.", Assert.Single(_clinical.Addenda).Text);
        var item = Assert.Single(cut.FindAll(".addenda li"));
        Assert.Contains("La pieza era la 47.", item.TextContent, StringComparison.Ordinal);
        Assert.Contains("Dra. Ana Gómez", item.TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".addendum-form"));
    }

    [Fact]
    public void NoNote_SaysWhy()
    {
        _clinical.Note = null;

        var cut = RenderAsAna();

        Assert.Contains("no tiene nota clínica", cut.Find(".alert-error").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePlanCard_ListsWhatIsLeftToDo_WithTheProgress()
    {
        ApprovedPlan();

        var cut = RenderAsAna();

        var card = cut.Find(".plan-work");
        Assert.Contains("PT-00001", card.QuerySelector(".plan-link")!.TextContent, StringComparison.Ordinal);
        Assert.Equal("1 de 3 realizados · 33%", card.QuerySelector(".progress-text")!.TextContent);
        var items = cut.FindAll(".plan-item");
        Assert.Equal(2, items.Count);
        Assert.Contains("RES-02", items[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("16 · MO", items[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("Fase 1", items[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("38", items[1].TextContent, StringComparison.Ordinal);
        Assert.Contains("Fase 2", items[1].TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void HechoHoy_AddsThePlanItemToTheNote_AndSavingSendsIt()
    {
        var plan = ApprovedPlan();
        var cut = RenderAsAna();

        cut.InvokeAsync(() => cut.FindAll(".plan-item button.do-item")[0].Click());

        var row = Assert.Single(cut.FindAll(".lines tbody tr"));
        Assert.Contains("RES-02", row.TextContent, StringComparison.Ordinal);
        Assert.Equal("PT-00001", row.QuerySelector(".plan-tag")!.TextContent);
        Assert.Equal("✓ En esta nota", cut.FindAll(".plan-item")[0].QuerySelector(".in-note")!.TextContent);
        Assert.Single(cut.FindAll(".plan-item button.do-item"));
        Assert.Equal("Cambios sin guardar", cut.Find(".note-state").TextContent);

        Click(cut, "Guardar borrador");

        var line = Assert.Single(Assert.Single(_clinical.Saves).Procedures);
        Assert.Equal((plan.Items[0].Id, 16, "MO"), (line.PlanItemId, line.Tooth, line.Surfaces));
        Assert.Equal("PT-00001", cut.Find(".lines .plan-tag").TextContent);
        Assert.Equal("✓ En esta nota", cut.FindAll(".plan-item")[0].QuerySelector(".in-note")!.TextContent);
    }

    [Fact]
    public void RemovingAPlanLine_OffersTheItemAgain()
    {
        ApprovedPlan();
        var cut = RenderAsAna();
        cut.InvokeAsync(() => cut.FindAll(".plan-item button.do-item")[1].Click());

        Click(cut, "Quitar");

        Assert.Empty(cut.FindAll(".lines tbody tr"));
        Assert.Equal(2, cut.FindAll(".plan-item button.do-item").Count);
    }

    [Fact]
    public void NoChargeNotes_CannotTakePlanItems()
    {
        ApprovedPlan();
        var cut = RenderAsAna();

        cut.InvokeAsync(() => cut.Find(".no-charge input").Change(true));

        Assert.All(cut.FindAll(".plan-item button.do-item"), b => Assert.True(b.HasAttribute("disabled")));
    }

    [Fact]
    public void WithoutAnActivePlan_ThereIsNoPlanCard()
        => Assert.Empty(RenderAsAna().FindAll(".plan-work"));

    [Fact]
    public void AnotherDentist_DoesNotGetThePlanCard()
    {
        ApprovedPlan();

        Assert.Empty(RenderAs(Roles.Dentist, FakeSchedulingApi.Carlos).FindAll(".plan-work"));
    }

    [Fact]
    public void AClosedNote_ShowsWhichLinesCameFromThePlan()
    {
        var plan = ApprovedPlan();
        _clinical.Note = _clinical.Note! with
        {
            Id = Guid.NewGuid(),
            Status = "Closed",
            Version = 2,
            ClosedAt = FakeSchedulingApi.At(10, 40),
            Procedures =
            [
                new NoteProcedureDto(plan.Items[2].ProcedureId, "EXO-01", "Extracción simple", 38, null, 1, 2500m, 2500m)
                {
                    PlanItemId = plan.Items[2].Id,
                    PlanNumber = "PT-00001",
                },
            ],
        };

        var cut = RenderAsAna();

        Assert.Equal("PT-00001", cut.Find(".lines .plan-tag").TextContent);
        Assert.Empty(cut.FindAll(".plan-work"));
    }
}
