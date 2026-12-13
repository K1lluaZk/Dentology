using Dentology.Client.Features.Clinical;
using Dentology.Contracts.Dtos.Clinical;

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
}
