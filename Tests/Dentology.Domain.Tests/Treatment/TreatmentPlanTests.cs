using Dentology.Domain.Clinical;
using Dentology.Domain.Treatment;

namespace Dentology.Domain.Tests.Treatment;

public class TreatmentPlanTests
{
    private static readonly Guid Branch = Guid.NewGuid();
    private static readonly Guid OtherBranch = Guid.NewGuid();
    private static readonly DateTime Now = new(2026, 12, 13, 15, 0, 0, DateTimeKind.Utc);

    private static readonly Procedure Resin = new("RES-01", "Resina", 1800m, ProcedureCategory.Restorative, ChargeUnit.PerSurface);
    private static readonly Procedure RootCanal = new("END-02", "Endodoncia", 14000m, ProcedureCategory.Endodontics, ChargeUnit.PerTooth);

    private static TreatmentPlanItem Item(int phase, Procedure procedure, int? tooth, ToothSurfaces surfaces = ToothSurfaces.None, Guid? branch = null)
        => new(phase, new NoteProcedure(procedure, branch ?? Branch, tooth, surfaces, 1), null);

    private static TreatmentPlan Draft()
    {
        var plan = new TreatmentPlan(Guid.NewGuid(), 1, Guid.NewGuid());
        plan.Revise(
            Branch,
            "Rehabilitación",
            [new TreatmentPhase(1, "Urgencia"), new TreatmentPhase(2, null)],
            [
                Item(1, RootCanal, 46),
                Item(2, Resin, 16, ToothSurfaces.Mesial | ToothSurfaces.Occlusal),
            ]);
        return plan;
    }

    [Fact]
    public void NewPlan_IsADraft_AtVersionOneOnceSaved()
    {
        var plan = Draft();

        Assert.Equal(TreatmentPlanStatus.Draft, plan.Status);
        Assert.Equal(1, plan.Version);
        Assert.Equal("PT-00001", TreatmentPlan.FormatNumber(plan.Number));
        Assert.All(plan.Items, i => Assert.Equal(PlanItemStatus.Proposed, i.Status));
    }

    [Fact]
    public void Items_ArePricedLikeNoteLines()
    {
        var plan = Draft();

        Assert.Equal(14000m, plan.Items[0].Amount);
        Assert.Equal(2, plan.Items[1].Quantity);
        Assert.Equal(3600m, plan.Items[1].Amount);
        Assert.Equal(17600m, plan.Total);
        Assert.Equal(0m, plan.ApprovedTotal);
    }

    [Fact]
    public void Revise_ChecksPhasesAndItems()
    {
        var plan = new TreatmentPlan(Guid.NewGuid(), 2, Guid.NewGuid());

        Assert.ThrowsAny<ArgumentException>(() => plan.Revise(Branch, null, [], []));
        Assert.ThrowsAny<ArgumentException>(() => plan.Revise(Branch, null, [new TreatmentPhase(2, null)], []));
        Assert.ThrowsAny<ArgumentException>(() => plan.Revise(Branch, null, [new TreatmentPhase(1, null)], [Item(2, RootCanal, 46)]));
        Assert.ThrowsAny<ArgumentException>(() => plan.Revise(Guid.Empty, null, [new TreatmentPhase(1, null)], []));
        Assert.ThrowsAny<ArgumentException>(() => plan.Revise(Branch, new string('x', 121), [new TreatmentPhase(1, null)], []));
        Assert.ThrowsAny<ArgumentException>(() => new TreatmentPhase(11, null));
        Assert.Equal(0, plan.Version);
    }

    [Fact]
    public void AnEmptyDraft_CanBeSaved_ButNotApproved()
    {
        var plan = new TreatmentPlan(Guid.NewGuid(), 3, Guid.NewGuid());
        plan.Revise(Branch, null, [new TreatmentPhase(1, "  ")], []);

        Assert.Null(plan.Phases[0].Name);
        Assert.Throws<InvalidOperationException>(() => plan.Approve([Guid.NewGuid()], Guid.NewGuid(), null, Now));
    }

    [Fact]
    public void ApprovingEveryItem_ApprovesThePlan()
    {
        var plan = Draft();
        var by = Guid.NewGuid();

        plan.Approve([.. plan.Items.Select(i => i.Id)], by, " Firmado ", Now);

        Assert.Equal(TreatmentPlanStatus.Approved, plan.Status);
        Assert.All(plan.Items, i => Assert.Equal(PlanItemStatus.Approved, i.Status));
        Assert.Equal(plan.Total, plan.ApprovedTotal);
        Assert.Equal((Now, by, "Firmado"), (plan.DecidedAt!.Value, plan.DecidedBy!.Value, plan.DecisionNote));
        Assert.Equal(2, plan.Version);
    }

    [Fact]
    public void ApprovingSomeItems_IsAPartialApproval_TheRestDeclined()
    {
        var plan = Draft();

        plan.Approve([plan.Items[0].Id], Guid.NewGuid(), null, Now);

        Assert.Equal(TreatmentPlanStatus.PartiallyApproved, plan.Status);
        Assert.Equal(PlanItemStatus.Approved, plan.Items[0].Status);
        Assert.Equal(PlanItemStatus.Declined, plan.Items[1].Status);
        Assert.Equal(14000m, plan.ApprovedTotal);
    }

    [Fact]
    public void Approval_NeedsAtLeastOneOfItsOwnItems()
    {
        var plan = Draft();

        Assert.Throws<ArgumentException>(() => plan.Approve([], Guid.NewGuid(), null, Now));
        Assert.Throws<ArgumentException>(() => plan.Approve([Guid.NewGuid()], Guid.NewGuid(), null, Now));
        Assert.True(plan.IsDraft);
    }

    [Fact]
    public void Rejecting_DeclinesEverything()
    {
        var plan = Draft();

        plan.Reject(Guid.NewGuid(), "Lo pensará", Now);

        Assert.Equal(TreatmentPlanStatus.Rejected, plan.Status);
        Assert.All(plan.Items, i => Assert.Equal(PlanItemStatus.Declined, i.Status));
        Assert.False(plan.IsOpen);
    }

    [Fact]
    public void DecidedPlans_DoNotChange()
    {
        var plan = Draft();
        plan.Approve([plan.Items[0].Id], Guid.NewGuid(), null, Now);

        Assert.Throws<InvalidOperationException>(() => plan.Revise(Branch, null, [new TreatmentPhase(1, null)], []));
        Assert.Throws<InvalidOperationException>(() => plan.Approve([plan.Items[1].Id], Guid.NewGuid(), null, Now));
        Assert.Throws<InvalidOperationException>(() => plan.Reject(Guid.NewGuid(), null, Now));
    }

    [Fact]
    public void ApprovedPrices_DoNotFollowTheCatalog()
    {
        var procedure = new Procedure("COR-01", "Corona", 22000m, ProcedureCategory.Prosthodontics, ChargeUnit.PerTooth);
        var plan = new TreatmentPlan(Guid.NewGuid(), 4, Guid.NewGuid());
        plan.Revise(Branch, null, [new TreatmentPhase(1, null)], [Item(1, procedure, 11)]);
        plan.Approve([plan.Items[0].Id], Guid.NewGuid(), null, Now);

        procedure.Update("COR-01", "Corona", 25000m, isActive: true, ProcedureCategory.Prosthodontics, ChargeUnit.PerTooth);

        Assert.Equal(22000m, plan.Items[0].UnitPrice);
        Assert.Equal(22000m, plan.ApprovedTotal);
    }

    [Fact]
    public void Items_TakeTheBranchPrice()
    {
        var procedure = new Procedure("EXO-01", "Extracción", 2500m, ProcedureCategory.OralSurgery, ChargeUnit.PerTooth);
        procedure.SetBranchPrices(new Dictionary<Guid, decimal> { [OtherBranch] = 2000m });

        Assert.Equal(2000m, Item(1, procedure, 38, branch: OtherBranch).UnitPrice);
        Assert.Equal(2500m, Item(1, procedure, 38).UnitPrice);
    }

    [Theory]
    [InlineData(TreatmentPlanStatus.Draft)]
    [InlineData(TreatmentPlanStatus.Approved)]
    [InlineData(TreatmentPlanStatus.PartiallyApproved)]
    public void OpenPlans_CanBeCancelled_WithAReason(TreatmentPlanStatus status)
    {
        var plan = Draft();
        if (status == TreatmentPlanStatus.Approved)
        {
            plan.Approve([.. plan.Items.Select(i => i.Id)], Guid.NewGuid(), null, Now);
        }
        else if (status == TreatmentPlanStatus.PartiallyApproved)
        {
            plan.Approve([plan.Items[0].Id], Guid.NewGuid(), null, Now);
        }

        Assert.Throws<ArgumentException>(() => plan.Cancel(" ", Now));
        plan.Cancel(" Reemplazado por PT-00002 ", Now);

        Assert.Equal(TreatmentPlanStatus.Cancelled, plan.Status);
        Assert.Equal("Reemplazado por PT-00002", plan.DecisionNote);
        Assert.Equal(Now, plan.CancelledAt);
        Assert.Throws<InvalidOperationException>(() => plan.Cancel("otra vez", Now));
    }

    [Fact]
    public void RejectedPlans_CannotBeCancelled()
    {
        var plan = Draft();
        plan.Reject(Guid.NewGuid(), null, Now);

        Assert.Throws<InvalidOperationException>(() => plan.Cancel("x", Now));
    }

    [Fact]
    public void Decisions_UseUtc()
    {
        var plan = Draft();

        Assert.Throws<ArgumentException>(() => plan.Reject(Guid.NewGuid(), null, DateTime.Now));
    }

    [Fact]
    public void ItemNotes_AreTrimmedAndLimited()
    {
        var line = new NoteProcedure(RootCanal, Branch, 46, ToothSurfaces.None, 1);

        Assert.Equal("Urgente", new TreatmentPlanItem(1, line, "  Urgente ").Note);
        Assert.Null(new TreatmentPlanItem(1, line, " ").Note);
        Assert.ThrowsAny<ArgumentException>(() => new TreatmentPlanItem(1, line, new string('x', 201)));
    }

    [Fact]
    public void Procedure_SuggestedFor_KeepsEachConditionOnceInOrder()
    {
        var procedure = new Procedure("RES-01", "Resina", 1800m, ProcedureCategory.Restorative, ChargeUnit.PerSurface);

        procedure.SetSuggestedFor([ToothCondition.Fracture, ToothCondition.Caries, ToothCondition.Fracture]);

        Assert.Equal([ToothCondition.Caries, ToothCondition.Fracture], procedure.SuggestedFor);
        Assert.Throws<ArgumentOutOfRangeException>(() => procedure.SetSuggestedFor([(ToothCondition)99]));
    }
}
