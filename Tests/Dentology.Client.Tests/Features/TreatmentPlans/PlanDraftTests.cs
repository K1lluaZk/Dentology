using Dentology.Client.Features.TreatmentPlans;
using Dentology.Client.Tests.Features.Clinical;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Contracts.Dtos.Treatment;

namespace Dentology.Client.Tests.Features.TreatmentPlans;

public class PlanDraftTests
{
    private static readonly Guid Main = FakeClinicalApi.MainBranch;
    private static readonly Guid North = FakeClinicalApi.NorthBranch;
    private static readonly ProcedureDto Filling = FakeClinicalApi.Filling;
    private static readonly ProcedureDto Extraction = FakeClinicalApi.Extraction;
    private static readonly ProcedureDto Cleaning = FakeClinicalApi.Cleaning;

    [Fact]
    public void NewPlan_HasOneEmptyPhase_AndIsCleanUntilChanged()
    {
        var draft = new PlanDraft(null, Main);

        Assert.Single(draft.Phases);
        Assert.Equal((0, 0m, 0), (draft.Version, draft.Total, draft.ItemCount));
        Assert.False(draft.IsDirty);
        draft.Title = "Rehabilitación";
        Assert.True(draft.IsDirty);
    }

    [Fact]
    public void Add_FollowsTheChargeUnit()
    {
        var draft = new PlanDraft(null, Main);

        Assert.Equal("Plan_Error_ToothRequired", draft.Add(0, Extraction, null, null, 1, null));
        Assert.Equal("Plan_Error_Surfaces", draft.Add(0, Filling, 16, "", 1, null));
        Assert.Equal("Plan_Error_Tooth", draft.Add(0, Extraction, 19, null, 1, null));
        Assert.Equal("Plan_Error_Quantity", draft.Add(0, Cleaning, null, null, 0, null));
        Assert.Equal("Plan_Error_Phase", draft.Add(1, Cleaning, null, null, 1, null));

        Assert.Null(draft.Add(0, Filling, 16, "dom", 5, " Retocar "));
        Assert.Null(draft.Add(0, Extraction, 38, "MO", 3, null));
        Assert.Null(draft.Add(0, Cleaning, 11, "O", 2, null));

        var items = draft.Phases[0].Items;
        Assert.Equal(("MOD", 1, 3, 5400m, "Retocar"), (items[0].Surfaces, items[0].Quantity, items[0].Units, items[0].Amount, items[0].Note));
        Assert.Equal((null, 1, 2500m), (items[1].Surfaces, items[1].Quantity, items[1].Amount));
        Assert.Equal((null, 2, 5000m), (items[2].Surfaces, items[2].Quantity, items[2].Amount));
        Assert.Equal("16 · MOD", items[0].ToothText);
        Assert.Equal(12900m, draft.Total);
    }

    [Fact]
    public void Items_ShowTheBranchPrice_AndFollowABranchChange()
    {
        var draft = new PlanDraft(null, North);
        draft.Add(0, Filling, 16, "O", 1, null);
        Assert.Equal(2000m, draft.Total);

        draft.SetBranch(Main, [Filling]);

        Assert.Equal(1800m, draft.Total);
        Assert.Equal(Main, draft.ToRequest().BranchId);
    }

    [Fact]
    public void AFinding_BecomesAnItemOnItsToothAndSurfaces()
    {
        var draft = new PlanDraft(null, Main);
        var caries = new ToothMarkDto(26, "OD", ToothConditionNames.Caries, MarkStatuses.Finding, "Profunda");
        var catalog = new List<ProcedureDto> { Filling with { SuggestedFor = [ToothConditionNames.Caries] }, Extraction };

        Assert.False(draft.Covers(caries, catalog));
        Assert.Null(draft.AddFinding(0, catalog[0], caries));
        Assert.Null(draft.AddFinding(0, Extraction, new ToothMarkDto(48, null, ToothConditionNames.Extraction, MarkStatuses.Finding, null)));

        Assert.Equal((26, "OD", "Profunda"), (draft.Phases[0].Items[0].Tooth, draft.Phases[0].Items[0].Surfaces, draft.Phases[0].Items[0].Note));
        Assert.Equal((48, null), (draft.Phases[0].Items[1].Tooth, draft.Phases[0].Items[1].Surfaces));
        Assert.True(draft.Covers(caries, catalog));
        Assert.Equal("Plan_Error_Surfaces", draft.AddFinding(0, Filling, new ToothMarkDto(21, null, ToothConditionNames.Fracture, MarkStatuses.Finding, null)));
    }

    [Fact]
    public void Phases_CanBeAddedMovedAndRemovedWhenEmpty()
    {
        var draft = new PlanDraft(null, Main);
        draft.Add(0, Cleaning, null, null, 1, null);
        Assert.True(draft.AddPhase());

        Assert.False(draft.RemovePhase(0));
        draft.Move(draft.Phases[0].Items[0], 1);
        Assert.Empty(draft.Phases[0].Items);
        Assert.True(draft.RemovePhase(0));
        Assert.Single(draft.Phases);
        Assert.False(draft.RemovePhase(0));
        for (var i = 1; i < PlanDraft.MaxPhases; i++)
        {
            draft.AddPhase();
        }

        Assert.False(draft.AddPhase());
    }

    [Fact]
    public void ASavedPlan_LoadsItsPhasesAndItems_AndSendsThemBack()
    {
        var item = new TreatmentPlanItemDto(Guid.NewGuid(), 2, Filling.Id, "RES-02", "Resina", 16, "MO", 2, 1800m, 3600m, null, PlanItemStatuses.Proposed);
        var plan = new TreatmentPlanDto(
            Guid.NewGuid(), Guid.NewGuid(), "PT-00003", "Plan", TreatmentPlanStatuses.Draft, 4, Main, "Sede", Guid.NewGuid(), "Dra.", DateTime.UtcNow,
            [new TreatmentPhaseDto(1, "Urgencia"), new TreatmentPhaseDto(2, null)], [item], 3600m, 0m, null, null, null, null);

        var draft = new PlanDraft(plan, North);
        var request = draft.ToRequest();

        Assert.False(draft.IsDirty);
        Assert.Equal((4, Main, "Plan"), (request.BaseVersion, request.BranchId, request.Title));
        Assert.Equal(["Urgencia", null], request.Phases.Select(p => p.Name));
        Assert.Empty(request.Phases[0].Items);
        var sent = Assert.Single(request.Phases[1].Items);
        Assert.Equal((16, "MO", 1), (sent.Tooth, sent.Surfaces, sent.Quantity));
        Assert.Equal(3600m, draft.Total);
    }
}
