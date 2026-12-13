using Dentology.Application.Clinical;
using Dentology.Application.Tests.Scheduling;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Domain.Billing;
using Dentology.Domain.Clinical;
using Dentology.Domain.Scheduling;
using Dentology.Domain.Treatment;
using Dentology.Infrastructure.Exceptions;
using Moq;

namespace Dentology.Application.Tests.Clinical;

/// <summary>Clinical note per appointment: draft, close (→ PendingPayment), addenda. "Now" is Saturday 11:00 local.</summary>
public class ClinicalNoteServiceTests
{
    private readonly SchedulingFixture _clinic = new();
    private readonly Mock<IClinicalRepository> _clinical = new();
    private readonly Mock<IBillingRepository> _billing = new();
    private readonly Mock<ITreatmentPlanRepository> _plans = new();
    private readonly List<TreatmentPlan> _planList = [];
    private readonly List<Charge> _charges = [];
    private readonly List<ClinicalNote> _notes = [];
    private readonly List<ClinicalNoteAddendum> _addenda = [];
    private readonly Procedure _resin = new("RES-01", "Restauración con resina", 3500m);
    private readonly Procedure _old = new("OLD-01", "Antiguo", 100m);
    private readonly Procedure _filling = new("RES-02", "Resina por superficie", 1800m, ProcedureCategory.Restorative, ChargeUnit.PerSurface);
    private readonly Procedure _extraction = new("EXO-01", "Extracción simple", 2500m, ProcedureCategory.OralSurgery, ChargeUnit.PerTooth);
    private readonly Appointment _appointment;

    public ClinicalNoteServiceTests()
    {
        _old.Update("OLD-01", "Antiguo", 100m, isActive: false, ProcedureCategory.Other, ChargeUnit.General);
        IReadOnlyList<Procedure> catalog = [_resin, _old, _filling, _extraction];
        _clinical.Setup(c => c.GetProceduresAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<Guid> ids, CancellationToken _) => [.. catalog.Where(p => ids.Contains(p.Id))]);
        _clinical.Setup(c => c.GetNoteByAppointmentAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => _notes.FirstOrDefault(n => n.AppointmentId == id));
        _clinical.Setup(c => c.AddNoteAsync(It.IsAny<ClinicalNote>(), It.IsAny<CancellationToken>()))
            .Callback<ClinicalNote, CancellationToken>((note, _) => _notes.Add(note));
        _clinical.Setup(c => c.AddAddendumAsync(It.IsAny<ClinicalNoteAddendum>(), It.IsAny<CancellationToken>()))
            .Callback<ClinicalNoteAddendum, CancellationToken>((addendum, _) => _addenda.Add(addendum));
        _billing.Setup(b => b.AddChargesAsync(It.IsAny<IEnumerable<Charge>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<Charge>, CancellationToken>((charges, _) => _charges.AddRange(charges));
        _clinic.Branches.Setup(b => b.GetByIdAsync(_clinic.Branch.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_clinic.Branch);
        _plans.Setup(p => p.GetByPatientAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid patientId, CancellationToken _) => [.. _planList.Where(p => p.PatientId == patientId)]);

        _appointment = _clinic.Book(_clinic.Camila.Id, _clinic.Dentist, _clinic.Chairs[0], 10, today: true);
        _appointment.CheckIn(SchedulingFixture.TodayUtc(9, 50));
        _appointment.StartTreatment(SchedulingFixture.TodayUtc(10));
        _clinic.SignInAs(_clinic.Dentist);
    }

    private ClinicalNoteService Service() => new(
        _clinical.Object,
        _plans.Object,
        _billing.Object,
        _clinic.Scheduling.Object,
        _clinic.Patients.Object,
        _clinic.Users.Object,
        _clinic.Lookup(),
        _clinic.UnitOfWork.Object,
        _clinic.Notifier.Object,
        _clinic.CurrentUser.Object,
        _clinic.Time);

    private SaveClinicalNoteRequest Draft(int baseVersion = 0, int? tooth = 46) => new()
    {
        BaseVersion = baseVersion,
        Reason = "Molestia al masticar",
        TreatmentDone = "Resina en 46",
        Procedures = [new NoteProcedureRequest { ProcedureId = _resin.Id, Tooth = tooth, Quantity = 1 }],
    };

    [Fact]
    public async Task Get_BeforeTheFirstSave_IsAnEmptyDraft()
    {
        var dto = await Service().GetAsync(_appointment.Id);

        Assert.Null(dto.Id);
        Assert.Equal(0, dto.Version);
        Assert.Equal("Draft", dto.Status);
        Assert.Equal("Dr. Carlos Méndez", dto.DentistName);
        Assert.Equal(new DateTime(2026, 12, 12, 10, 0, 0), dto.AppointmentStart);
    }

    [Fact]
    public async Task Get_WithoutNoteAndNotInTreatment_Is404()
    {
        var booked = _clinic.Book(_clinic.Luis.Id, _clinic.Dentist, null, 15);

        await Assert.ThrowsAsync<NotFoundException>(() => Service().GetAsync(booked.Id));
    }

    [Fact]
    public async Task SaveDraft_CreatesTheNoteWithCatalogPrices()
    {
        var dto = await Service().SaveDraftAsync(_appointment.Id, Draft());

        var note = Assert.Single(_notes);
        Assert.Equal(note.Id, dto.Id);
        Assert.Equal(1, dto.Version);
        Assert.Equal(3500m, dto.Total);
        Assert.Equal(46, Assert.Single(dto.Procedures).Tooth);
        _clinic.VerifySaved(Times.Once());
    }

    [Fact]
    public async Task SaveDraft_OnAnOldVersion_Is409()
    {
        await Service().SaveDraftAsync(_appointment.Id, Draft());

        var error = await Assert.ThrowsAsync<ConflictException>(() => Service().SaveDraftAsync(_appointment.Id, Draft(baseVersion: 0)));

        Assert.Equal(ClinicalErrorCodes.NoteOutdated, error.Code);
    }

    [Theory]
    [InlineData(19, ClinicalErrorCodes.InvalidTooth)]
    [InlineData(null, null)]
    public async Task SaveDraft_ChecksTheTooth(int? tooth, string? code)
    {
        if (code is null)
        {
            Assert.Null(Assert.Single((await Service().SaveDraftAsync(_appointment.Id, Draft(tooth: tooth))).Procedures).Tooth);
            return;
        }

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => Service().SaveDraftAsync(_appointment.Id, Draft(tooth: tooth)));
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task SaveDraft_WithAnInactiveProcedure_Is400()
    {
        var request = Draft();
        request.Procedures[0].ProcedureId = _old.Id;

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => Service().SaveDraftAsync(_appointment.Id, request));

        Assert.Equal(ClinicalErrorCodes.InvalidProcedure, error.Code);
        Assert.Empty(_notes);
    }

    [Fact]
    public async Task SaveDraft_NoChargeWithProcedures_Is400()
    {
        var request = Draft();
        request.NoCharge = true;

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => Service().SaveDraftAsync(_appointment.Id, request));

        Assert.Equal(ClinicalErrorCodes.NoChargeWithProcedures, error.Code);
    }

    [Fact]
    public async Task AnotherDentist_CannotWriteTheNote()
    {
        _clinic.SignInAs(_clinic.OtherDentist);

        await Assert.ThrowsAsync<ForbiddenException>(() => Service().SaveDraftAsync(_appointment.Id, Draft()));
    }

    [Fact]
    public async Task Close_SendsToBilling_RecordsTheHistory_AndNotifies()
    {
        await Service().SaveDraftAsync(_appointment.Id, Draft());

        var dto = await Service().CloseAsync(_appointment.Id, new CloseClinicalNoteRequest { Version = 1 });

        Assert.Equal("Closed", dto.Status);
        Assert.Equal(new DateTime(2026, 12, 12, 11, 0, 0), dto.ClosedAt);
        Assert.Equal("Dr. Carlos Méndez", dto.ClosedBy);
        Assert.Equal(AppointmentStatus.PendingPayment, _appointment.Status);
        Assert.Equal(AppointmentStatus.PendingPayment, Assert.Single(_clinic.History).ToStatus);
        Assert.Contains((_clinic.Branch.Id, new DateOnly(2026, 12, 12), (Guid?)_appointment.Id), _clinic.Notifications);
        var charge = Assert.Single(_charges);
        Assert.Equal((_clinic.Camila.Id, _appointment.Id, "RES-01", 46, 3500m), (charge.PatientId, charge.AppointmentId, charge.Code, charge.Tooth, charge.Balance));
        Assert.Equal(SchedulingFixture.TodayUtc(11), charge.ChargedAt);
    }

    [Fact]
    public async Task Close_NoCharge_CompletesTheVisit_WithoutCharges()
    {
        var request = Draft();
        request.Procedures.Clear();
        request.NoCharge = true;
        await Service().SaveDraftAsync(_appointment.Id, request);

        await Service().CloseAsync(_appointment.Id, new CloseClinicalNoteRequest { Version = 1 });

        Assert.Empty(_charges);
        Assert.Equal(AppointmentStatus.Completed, _appointment.Status);
        Assert.Equal([AppointmentStatus.PendingPayment, AppointmentStatus.Completed], _clinic.History.Select(h => h.ToStatus));
    }

    [Fact]
    public async Task Close_WithoutProcedures_AsksForThemOrNoCharge()
    {
        var request = Draft();
        request.Procedures.Clear();
        await Service().SaveDraftAsync(_appointment.Id, request);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => Service().CloseAsync(_appointment.Id, new CloseClinicalNoteRequest { Version = 1 }));

        Assert.Equal(ClinicalErrorCodes.ProceduresRequired, error.Code);
        Assert.Equal(AppointmentStatus.InTreatment, _appointment.Status);
    }

    [Fact]
    public async Task Close_WithoutWhatWasDone_Is400()
    {
        var request = Draft();
        request.TreatmentDone = " ";
        await Service().SaveDraftAsync(_appointment.Id, request);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => Service().CloseAsync(_appointment.Id, new CloseClinicalNoteRequest { Version = 1 }));

        Assert.Equal(ClinicalErrorCodes.TreatmentRequired, error.Code);
    }

    [Fact]
    public async Task AfterClosing_TheDraftIsLocked_AndAddendaAreAccepted()
    {
        await Service().SaveDraftAsync(_appointment.Id, Draft());
        await Service().CloseAsync(_appointment.Id, new CloseClinicalNoteRequest { Version = 1 });

        var edit = await Assert.ThrowsAsync<ConflictException>(() => Service().SaveDraftAsync(_appointment.Id, Draft(baseVersion: 2)));
        var dto = await Service().AddAddendumAsync(_appointment.Id, new AddAddendumRequest { Text = "Control en 15 días" });

        Assert.Equal(ClinicalErrorCodes.NoteClosed, edit.Code);
        Assert.Equal("Control en 15 días", Assert.Single(_addenda).Text);
        Assert.Equal("Control en 15 días", Assert.Single(dto.Addenda).Text);
    }

    [Fact]
    public async Task Addendum_OnADraft_Is409()
    {
        await Service().SaveDraftAsync(_appointment.Id, Draft());

        var error = await Assert.ThrowsAsync<ConflictException>(() => Service().AddAddendumAsync(_appointment.Id, new AddAddendumRequest { Text = "x" }));

        Assert.Equal(ClinicalErrorCodes.NoteNotClosed, error.Code);
    }

    [Fact]
    public async Task SaveDraft_PerSurface_ChargesEachSurface_AtTheBranchPrice()
    {
        _filling.SetBranchPrices(new Dictionary<Guid, decimal> { [_clinic.Branch.Id] = 2000m });
        var request = Draft();
        request.Procedures = [new NoteProcedureRequest { ProcedureId = _filling.Id, Tooth = 46, Surfaces = "dom" }];

        var line = Assert.Single((await Service().SaveDraftAsync(_appointment.Id, request)).Procedures);

        Assert.Equal(("MOD", 3, 2000m, 6000m), (line.Surfaces, line.Quantity, line.UnitPrice, line.Amount));
    }

    [Theory]
    [InlineData("RES-02", null, "MOD", 1, ClinicalErrorCodes.ToothRequired)]
    [InlineData("RES-02", 46, null, 1, ClinicalErrorCodes.SurfacesRequired)]
    [InlineData("RES-02", 46, "MXZ", 1, ClinicalErrorCodes.InvalidSurfaces)]
    [InlineData("RES-02", 46, "MOD", 2, ClinicalErrorCodes.InvalidQuantity)]
    [InlineData("EXO-01", null, null, 1, ClinicalErrorCodes.ToothRequired)]
    [InlineData("EXO-01", 48, "O", 1, ClinicalErrorCodes.InvalidSurfaces)]
    [InlineData("EXO-01", 48, null, 2, ClinicalErrorCodes.InvalidQuantity)]
    [InlineData("RES-01", 46, "O", 1, ClinicalErrorCodes.InvalidSurfaces)]
    public async Task SaveDraft_FollowsTheChargeUnit(string code, int? tooth, string? surfaces, int quantity, string expected)
    {
        var procedure = new[] { _resin, _filling, _extraction }.Single(p => p.Code == code);
        var request = Draft();
        request.Procedures = [new NoteProcedureRequest { ProcedureId = procedure.Id, Tooth = tooth, Surfaces = surfaces, Quantity = quantity }];

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => Service().SaveDraftAsync(_appointment.Id, request));

        Assert.Equal(expected, error.Code);
        Assert.Empty(_notes);
    }

    [Fact]
    public async Task Close_ChargesKeepTheSurfaces_AndIgnoreLaterPriceChanges()
    {
        var request = Draft();
        request.Procedures = [new NoteProcedureRequest { ProcedureId = _filling.Id, Tooth = 36, Surfaces = "OD" }];
        await Service().SaveDraftAsync(_appointment.Id, request);
        await Service().CloseAsync(_appointment.Id, new CloseClinicalNoteRequest { Version = 1 });

        _filling.Update("RES-02", "Resina", 2500m, true, ProcedureCategory.Restorative, ChargeUnit.PerSurface);
        var note = await Service().GetAsync(_appointment.Id);

        var charge = Assert.Single(_charges);
        Assert.Equal((36, ToothSurfaces.Occlusal | ToothSurfaces.Distal, 3600m), (charge.Tooth, charge.Surfaces, charge.Amount));
        Assert.Equal(3600m, note.Total);
    }

    /// <summary>An approved plan of Camila: resin 16 MO (approved at 1,800 per surface) and an extraction of 48.</summary>
    private TreatmentPlan ApprovedPlan(bool approveExtraction = true)
    {
        var plan = new TreatmentPlan(_clinic.Camila.Id, 1, _clinic.Dentist.Id);
        plan.Revise(
            _clinic.Branch.Id,
            "Rehabilitación",
            [new TreatmentPhase(1, null)],
            [
                new TreatmentPlanItem(1, new NoteProcedure(_filling, _clinic.Branch.Id, 16, ToothSurfaces.Mesial | ToothSurfaces.Occlusal, 1), null),
                new TreatmentPlanItem(1, new NoteProcedure(_extraction, _clinic.Branch.Id, 48, ToothSurfaces.None, 1), null),
            ]);
        plan.Approve(
            approveExtraction ? [.. plan.Items.Select(i => i.Id)] : [plan.Items[0].Id],
            _clinic.Receptionist.Id,
            null,
            SchedulingFixture.TodayUtc(9));
        _planList.Add(plan);
        return plan;
    }

    private SaveClinicalNoteRequest PlanDraft(params Guid[] itemIds)
    {
        var request = Draft();
        request.Procedures = [.. itemIds.Select(id => new NoteProcedureRequest { PlanItemId = id })];
        return request;
    }

    [Fact]
    public async Task SaveDraft_APlanItem_CopiesTheItemAtTheApprovedPrice()
    {
        var plan = ApprovedPlan();
        _filling.Update("RES-02", "Resina por superficie", 2200m, isActive: true, ProcedureCategory.Restorative, ChargeUnit.PerSurface);

        var dto = await Service().SaveDraftAsync(_appointment.Id, PlanDraft(plan.Items[0].Id));

        var line = Assert.Single(dto.Procedures);
        Assert.Equal(("RES-02", 16, "MO", 2, 1800m, 3600m), (line.Code, line.Tooth, line.Surfaces, line.Quantity, line.UnitPrice, line.Amount));
        Assert.Equal((plan.Items[0].Id, "PT-00001"), (line.PlanItemId, line.PlanNumber));
        Assert.Equal(PlanItemStatus.Approved, plan.Items[0].Status);
    }

    [Fact]
    public async Task SaveDraft_RefusesItemsThatAreNotPendingInAnApprovedPlan()
    {
        var plan = ApprovedPlan(approveExtraction: false);
        var other = new TreatmentPlan(_clinic.Luis.Id, 2, _clinic.Dentist.Id);
        other.Revise(_clinic.Branch.Id, null, [new TreatmentPhase(1, null)], [new TreatmentPlanItem(1, new NoteProcedure(_resin, _clinic.Branch.Id, 11, ToothSurfaces.None, 1), null)]);
        other.Approve([other.Items[0].Id], _clinic.Receptionist.Id, null, SchedulingFixture.TodayUtc(9));
        _planList.Add(other);

        foreach (var itemId in new[] { plan.Items[1].Id, other.Items[0].Id, Guid.NewGuid() })
        {
            var error = await Assert.ThrowsAsync<BusinessRuleException>(() => Service().SaveDraftAsync(_appointment.Id, PlanDraft(itemId)));
            Assert.Equal(ClinicalErrorCodes.InvalidPlanItem, error.Code);
        }

        var twice = await Assert.ThrowsAsync<BusinessRuleException>(() => Service().SaveDraftAsync(_appointment.Id, PlanDraft(plan.Items[0].Id, plan.Items[0].Id)));
        Assert.Equal(ClinicalErrorCodes.InvalidPlanItem, twice.Code);
    }

    [Fact]
    public async Task SaveDraft_MixesPlanAndCatalogLines_InTheOrderGiven()
    {
        var plan = ApprovedPlan();
        var request = PlanDraft(plan.Items[1].Id);
        request.Procedures.Insert(0, new NoteProcedureRequest { ProcedureId = _resin.Id, Tooth = 46, Quantity = 1 });

        var dto = await Service().SaveDraftAsync(_appointment.Id, request);

        Assert.Equal(["RES-01", "EXO-01"], dto.Procedures.Select(p => p.Code));
        Assert.Equal([null, plan.Items[1].Id], dto.Procedures.Select(p => p.PlanItemId));
    }

    [Fact]
    public async Task Close_MarksThePlanItemsDone_AndRecalculatesProgress()
    {
        var plan = ApprovedPlan();
        await Service().SaveDraftAsync(_appointment.Id, PlanDraft(plan.Items[0].Id));

        await Service().CloseAsync(_appointment.Id, new CloseClinicalNoteRequest { Version = 1 });

        Assert.Equal((PlanItemStatus.Done, _appointment.Id, SchedulingFixture.TodayUtc(11)), (plan.Items[0].Status, plan.Items[0].DoneInAppointmentId, plan.Items[0].DoneAt));
        Assert.Equal((1, 2, 50), (plan.DoneCount, plan.AcceptedCount, plan.Progress));
        Assert.Equal(TreatmentPlanStatus.Approved, plan.Status);
        var charge = Assert.Single(_charges);
        Assert.Equal(3600m, charge.Amount);
    }

    [Fact]
    public async Task Close_TheLastItem_CompletesThePlan()
    {
        var plan = ApprovedPlan(approveExtraction: false);
        await Service().SaveDraftAsync(_appointment.Id, PlanDraft(plan.Items[0].Id));

        await Service().CloseAsync(_appointment.Id, new CloseClinicalNoteRequest { Version = 1 });

        Assert.Equal((TreatmentPlanStatus.Completed, 100), (plan.Status, plan.Progress));
        Assert.Equal(SchedulingFixture.TodayUtc(11), plan.CompletedAt);
    }

    [Fact]
    public async Task Close_AfterThePlanWasCancelled_Is409_AndNothingCloses()
    {
        var plan = ApprovedPlan();
        await Service().SaveDraftAsync(_appointment.Id, PlanDraft(plan.Items[0].Id));
        plan.Cancel("Cambió de diagnóstico", SchedulingFixture.TodayUtc(10));

        var error = await Assert.ThrowsAsync<ConflictException>(() => Service().CloseAsync(_appointment.Id, new CloseClinicalNoteRequest { Version = 1 }));

        Assert.Equal(ClinicalErrorCodes.PlanItemUnavailable, error.Code);
        Assert.False(_notes[0].IsClosed);
        Assert.Equal(AppointmentStatus.InTreatment, _appointment.Status);
        Assert.Empty(_charges);
    }
}
