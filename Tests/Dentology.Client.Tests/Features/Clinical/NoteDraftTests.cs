using Dentology.Client.Features.Clinical;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Contracts.Dtos.Treatment;

namespace Dentology.Client.Tests.Features.Clinical;

public class NoteDraftTests
{
    private static readonly ClinicalNoteDto Saved = FakeClinicalApi.EmptyDraft(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTime.Today) with
    {
        Id = Guid.NewGuid(),
        Version = 4,
        Reason = "Dolor",
        Procedures = [new NoteProcedureDto(FakeClinicalApi.Resin.Id, "RES-01", "Resina", 46, null, 1, 3500m, 3500m)],
    };

    [Fact]
    public void StartsClean_AndNoticesChanges()
    {
        var draft = new NoteDraft(Saved);
        Assert.False(draft.IsDirty);

        draft.Reason = "Dolor  ";
        Assert.False(draft.IsDirty);

        draft.Lines.Clear();
        Assert.True(draft.IsDirty);
    }

    [Fact]
    public void ToRequest_SendsBlanksAsNull_AndTheBaseVersion()
    {
        var draft = new NoteDraft(Saved) { Findings = "   ", TreatmentDone = " Resina " };

        var request = draft.ToRequest();

        Assert.Equal(4, request.BaseVersion);
        Assert.Equal("Dolor", request.Reason);
        Assert.Null(request.Findings);
        Assert.Equal("Resina", request.TreatmentDone);
        Assert.Equal(46, Assert.Single(request.Procedures).Tooth);
    }

    [Fact]
    public void ClosingNeedsTreatment_AndProceduresOrNoCharge()
    {
        var draft = new NoteDraft(Saved);
        Assert.False(draft.HasTreatment);
        Assert.True(draft.HasChargeDecision);

        draft.Lines.Clear();
        Assert.False(draft.HasChargeDecision);
        draft.NoCharge = true;
        Assert.True(draft.HasChargeDecision);
    }

    [Theory]
    [InlineData(11, true)]
    [InlineData(48, true)]
    [InlineData(51, true)]
    [InlineData(85, true)]
    [InlineData(10, false)]
    [InlineData(19, false)]
    [InlineData(49, false)]
    [InlineData(56, false)]
    [InlineData(91, false)]
    [InlineData(5, false)]
    public void Teeth_UseFdiNotation(int number, bool valid) => Assert.Equal(valid, NoteDraft.IsValidTooth(number));

    [Fact]
    public void PerSurfaceLines_AreResentAsOneTooth_AndChangesToTheirSurfacesMakeTheDraftDirty()
    {
        var draft = new NoteDraft(Saved with
        {
            Procedures = [new NoteProcedureDto(FakeClinicalApi.Filling.Id, "RES-02", "Resina", 46, "MOD", 3, 1800m, 5400m)],
        });

        var line = Assert.Single(draft.Lines);
        Assert.Equal(("46 · MOD", 3, 1), (line.ToothText, line.Units, line.Quantity));
        Assert.Equal("MOD", Assert.Single(draft.ToRequest().Procedures).Surfaces);
        draft.Lines[0] = line with { Surfaces = "MO" };
        Assert.True(draft.IsDirty);
    }

    [Fact]
    public void APlanItem_IsAddedOnce_AndSentByItsId()
    {
        var draft = new NoteDraft(FakeClinicalApi.EmptyDraft(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new DateTime(2026, 12, 13, 10, 0, 0)));
        var item = new TreatmentPlanItemDto(Guid.NewGuid(), 1, FakeClinicalApi.Filling.Id, "RES-02", "Resina por superficie", 16, "MO", 2, 1800m, 3600m, null, PlanItemStatuses.Approved);
        var plan = new TreatmentPlanDto(
            Guid.NewGuid(), Guid.NewGuid(), "PT-00007", null, TreatmentPlanStatuses.Approved, 2, Guid.NewGuid(), "Sede", Guid.NewGuid(), "Dra.", DateTime.UtcNow,
            [new TreatmentPhaseDto(1, null)], [item], 3600m, 3600m, DateTime.UtcNow, null, null, null);
        draft.NoCharge = true;

        Assert.True(draft.AddPlanItem(plan, item));
        Assert.False(draft.AddPlanItem(plan, item));

        Assert.False(draft.NoCharge);
        Assert.True(draft.Does(item.Id));
        var line = Assert.Single(draft.Lines);
        Assert.Equal(("16 · MO", 2, "PT-00007"), (line.ToothText, line.Units, line.PlanNumber));
        var sent = Assert.Single(draft.ToRequest().Procedures);
        Assert.Equal((item.Id, FakeClinicalApi.Filling.Id), (sent.PlanItemId, sent.ProcedureId));
        Assert.True(draft.IsDirty);
    }
}
