using Dentology.Client.Features.Clinical;
using Dentology.Contracts.Dtos.Clinical;

namespace Dentology.Client.Tests.Features.Clinical;

public class OdontogramDraftTests
{
    private static OdontogramDraft Empty() => new(new OdontogramDto(Guid.NewGuid(), 0, 0, null, null, Dentitions.Permanent, null, null, []));

    private static OdontogramDraft WithCaries16()
        => new(new OdontogramDto(Guid.NewGuid(), 3, 3, DateTime.UtcNow, "Dr", Dentitions.Permanent, null, null,
            [new ToothMarkDto(16, "O", ToothConditionNames.Caries, MarkStatuses.Finding, null)]));

    [Fact]
    public void NewDraft_IsClean_AndKeepsItsBaseVersion()
    {
        var draft = WithCaries16();

        Assert.False(draft.IsDirty);
        Assert.Equal(3, draft.ToRequest(null).BaseVersion);
        Assert.Equal(1, draft.Findings);
        Assert.Equal(0, draft.Done);
    }

    [Fact]
    public void Add_PutsTheSurfacesInOrder_AndMakesTheDraftDirty()
    {
        var draft = Empty();

        Assert.Null(draft.Add(36, ToothConditionNames.Filling, MarkStatuses.Done, "dom", "  resina  "));

        var mark = Assert.Single(draft.Marks);
        Assert.Equal(new ToothMarkDto(36, "MOD", ToothConditionNames.Filling, MarkStatuses.Done, "resina"), mark);
        Assert.True(draft.IsDirty);
    }

    [Fact]
    public void Add_SameConditionAndStatus_JoinsTheSurfaces()
    {
        var draft = WithCaries16();

        draft.Add(16, ToothConditionNames.Caries, MarkStatuses.Finding, "MV", null);

        Assert.Equal("MOV", Assert.Single(draft.Marks).Surfaces);
    }

    [Fact]
    public void Add_SurfaceCondition_WithoutSurfaces_IsRefused()
    {
        var draft = Empty();

        Assert.Equal("Odontogram_Error_Surfaces", draft.Add(16, ToothConditionNames.Caries, MarkStatuses.Finding, "", null));
        Assert.Empty(draft.Marks);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(19)]
    [InlineData(56)]
    [InlineData(90)]
    public void Add_NotAnFdiTooth_IsRefused(int tooth)
        => Assert.Equal("Odontogram_Error_Tooth", Empty().Add(tooth, ToothConditionNames.Crown, MarkStatuses.Done, null, null));

    [Fact]
    public void Add_WholeToothCondition_DropsTheSurfaces()
    {
        var draft = Empty();

        draft.Add(11, ToothConditionNames.Crown, MarkStatuses.Done, "MO", null);

        Assert.Null(Assert.Single(draft.Marks).Surfaces);
    }

    [Fact]
    public void Missing_ReplacesTheToothsMarks_AndBlocksNewOnes()
    {
        var draft = WithCaries16();

        Assert.Null(draft.Add(16, ToothConditionNames.Missing, MarkStatuses.Done, null, null));
        Assert.True(draft.IsMissing(16));
        Assert.Equal(ToothConditionNames.Missing, Assert.Single(draft.MarksOf(16)).Condition);
        Assert.Equal("Odontogram_Error_Missing", draft.Add(16, ToothConditionNames.Crown, MarkStatuses.Done, null, null));
    }

    [Fact]
    public void RemovingWhatWasAdded_IsCleanAgain_AndTheNoteAloneIsNotAChange()
    {
        var draft = WithCaries16();
        draft.Add(21, ToothConditionNames.Crown, MarkStatuses.Done, null, null);

        draft.Remove(draft.MarksOf(21)[0]);
        draft.Note = "Revisión";

        Assert.False(draft.IsDirty);
    }

    [Fact]
    public void ChangingTheDentition_IsAChange()
    {
        var draft = Empty();

        draft.Dentition = Dentitions.Mixed;

        Assert.True(draft.IsDirty);
        Assert.Equal(Dentitions.Mixed, draft.ToRequest(null).Dentition);
    }

    [Fact]
    public void ToRequest_CarriesTheVisit_TheTrimmedNote_AndEveryMark()
    {
        var draft = WithCaries16();
        var visit = Guid.NewGuid();
        draft.Add(46, ToothConditionNames.RootCanal, MarkStatuses.Done, null, null);
        draft.Note = "  Endodoncia del 46  ";

        var request = draft.ToRequest(visit);

        Assert.Equal(visit, request.AppointmentId);
        Assert.Equal("Endodoncia del 46", request.Note);
        Assert.Equal([16, 46], request.Marks.Select(m => m.Tooth));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("xyz", null)]
    [InlineData("lvodm", "MODVL")]
    [InlineData("oo", "O")]
    public void Sorted_OrdersAndCleansTheLetters(string? input, string? expected)
        => Assert.Equal(expected, OdontogramDraft.Sorted(input));
}
