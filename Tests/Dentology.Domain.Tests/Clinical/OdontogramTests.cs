using Dentology.Domain.Clinical;

namespace Dentology.Domain.Tests.Clinical;

/// <summary>Sprints 10–11: marks follow their condition's surface rule; versions are never overwritten.</summary>
public class OdontogramTests
{
    private static readonly DateTime Monday = new(2026, 12, 14, 14, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Patient = Guid.NewGuid();

    private static ToothMark Caries(int tooth = 46, ToothSurfaces surfaces = ToothSurfaces.Occlusal)
        => new(tooth, surfaces, ToothCondition.Caries, MarkStatus.Finding);

    private static OdontogramVersion First(params ToothMark[] marks)
        => OdontogramVersion.Next(Patient, null, Dentition.Permanent, marks, null, null, Monday)!;

    [Theory]
    [InlineData(ToothCondition.Caries, SurfaceRule.Surfaces)]
    [InlineData(ToothCondition.Filling, SurfaceRule.Surfaces)]
    [InlineData(ToothCondition.Sealant, SurfaceRule.Surfaces)]
    [InlineData(ToothCondition.Fracture, SurfaceRule.Either)]
    [InlineData(ToothCondition.Other, SurfaceRule.Either)]
    [InlineData(ToothCondition.Crown, SurfaceRule.WholeTooth)]
    [InlineData(ToothCondition.RootCanal, SurfaceRule.WholeTooth)]
    [InlineData(ToothCondition.Implant, SurfaceRule.WholeTooth)]
    [InlineData(ToothCondition.Missing, SurfaceRule.WholeTooth)]
    [InlineData(ToothCondition.Extraction, SurfaceRule.WholeTooth)]
    public void EveryCondition_HasASurfaceRule(ToothCondition condition, SurfaceRule rule)
        => Assert.Equal(rule, ToothConditions.RuleFor(condition));

    [Fact]
    public void Mark_FollowsTheSurfaceRule()
    {
        Assert.Throws<ArgumentException>(() => new ToothMark(46, ToothSurfaces.None, ToothCondition.Caries, MarkStatus.Finding));
        Assert.Throws<ArgumentException>(() => new ToothMark(46, ToothSurfaces.Occlusal, ToothCondition.Crown, MarkStatus.Done));
        Assert.Equal(ToothSurfaces.None, new ToothMark(46, ToothSurfaces.None, ToothCondition.Fracture, MarkStatus.Finding).Surfaces);
        Assert.Equal(ToothSurfaces.Mesial, new ToothMark(46, ToothSurfaces.Mesial, ToothCondition.Fracture, MarkStatus.Finding).Surfaces);
    }

    [Theory]
    [InlineData(19)]
    [InlineData(56)]
    [InlineData(90)]
    public void Mark_NeedsAnFdiTooth(int tooth)
        => Assert.Throws<ArgumentOutOfRangeException>(() => Caries(tooth));

    [Fact]
    public void Mark_TrimsTheNote_AndLimitsIt()
    {
        Assert.Equal("Sensible al frío", new ToothMark(46, ToothSurfaces.Occlusal, ToothCondition.Caries, MarkStatus.Finding, "  Sensible al frío ").Note);
        Assert.Null(new ToothMark(46, ToothSurfaces.Occlusal, ToothCondition.Caries, MarkStatus.Finding, "  ").Note);
        Assert.Throws<ArgumentOutOfRangeException>(() => new ToothMark(46, ToothSurfaces.Occlusal, ToothCondition.Caries, MarkStatus.Finding, new string('x', 201)));
    }

    [Fact]
    public void FirstVersion_IsNumberOne_WithItsMarksInToothOrder()
    {
        var version = First(Caries(46), new ToothMark(11, ToothSurfaces.None, ToothCondition.Crown, MarkStatus.Done));

        Assert.Equal((1, Monday, Dentition.Permanent), (version.Number, version.RecordedAt, version.Dentition));
        Assert.Equal([11, 46], version.Marks.Select(m => m.Tooth));
    }

    [Fact]
    public void Saving_AddsTheNextVersion_AndKeepsTheOldOne()
    {
        var first = First(Caries(46));

        var second = OdontogramVersion.Next(Patient, first, Dentition.Permanent,
            [new ToothMark(46, ToothSurfaces.Occlusal, ToothCondition.Filling, MarkStatus.Done)], null, "Resina en 46", Monday.AddDays(7))!;

        Assert.Equal(2, second.Number);
        Assert.Equal("Resina en 46", second.Note);
        Assert.Equal(ToothCondition.Caries, Assert.Single(first.Marks).Condition);
        Assert.Equal(ToothCondition.Filling, Assert.Single(second.Marks).Condition);
    }

    [Fact]
    public void TheSameChart_InAnyOrder_AddsNoVersion()
    {
        var crown = new ToothMark(11, ToothSurfaces.None, ToothCondition.Crown, MarkStatus.Done);
        var first = First(Caries(46), crown);

        Assert.Null(OdontogramVersion.Next(Patient, first, Dentition.Permanent,
            [crown, Caries(46)], null, "otra nota", Monday.AddDays(1)));
        Assert.NotNull(OdontogramVersion.Next(Patient, first, Dentition.Mixed, [crown, Caries(46)], null, null, Monday.AddDays(1)));
        Assert.NotNull(OdontogramVersion.Next(Patient, first, Dentition.Permanent,
            [crown, Caries(46, ToothSurfaces.Occlusal | ToothSurfaces.Distal)], null, null, Monday.AddDays(1)));
    }

    [Fact]
    public void AConditionTwice_OnOneTooth_IsRefused()
        => Assert.Throws<ArgumentException>(() => First(Caries(46), Caries(46, ToothSurfaces.Distal)));

    [Fact]
    public void TheSameCondition_AsFindingAndDone_IsAllowed()
    {
        var version = First(Caries(46), new ToothMark(46, ToothSurfaces.Mesial, ToothCondition.Caries, MarkStatus.Done));

        Assert.Equal(2, version.Marks.Count);
    }

    [Fact]
    public void AMissingTooth_HasNoOtherMarks()
        => Assert.Throws<ArgumentException>(() => First(
            new ToothMark(36, ToothSurfaces.None, ToothCondition.Missing, MarkStatus.Done),
            new ToothMark(36, ToothSurfaces.None, ToothCondition.Crown, MarkStatus.Done)));

    [Fact]
    public void AnotherPatientsVersion_CannotBeTheBase()
        => Assert.Throws<ArgumentException>(() => OdontogramVersion.Next(Guid.NewGuid(), First(Caries()), Dentition.Permanent, [], null, null, Monday));

    [Fact]
    public void TooManyMarks_OrALongNote_AreRefused()
    {
        var many = Enumerable.Range(0, OdontogramVersion.MaxMarks + 1).Select(_ => Caries()).ToList();

        Assert.Throws<ArgumentOutOfRangeException>(() => OdontogramVersion.Next(Patient, null, Dentition.Permanent, many, null, null, Monday));
        Assert.Throws<ArgumentOutOfRangeException>(() => OdontogramVersion.Next(Patient, null, Dentition.Permanent, [], null, new string('x', 501), Monday));
    }
}
