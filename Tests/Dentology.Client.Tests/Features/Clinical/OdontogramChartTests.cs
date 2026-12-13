using Bunit;
using Dentology.Client.Features.Clinical;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Contracts.Odontogram;

namespace Dentology.Client.Tests.Features.Clinical;

public class OdontogramChartTests : SpanishTestContext
{
    private IRenderedComponent<OdontogramChart> RenderChart(
        string dentition, IReadOnlyList<ToothMarkDto> marks, Action<(int Tooth, char? Surface)>? onPick = null, bool readOnly = false, int? selected = null)
        => Render<OdontogramChart>(p => p
            .Add(x => x.Dentition, dentition)
            .Add(x => x.Marks, marks)
            .Add(x => x.ReadOnly, readOnly)
            .Add(x => x.SelectedTooth, selected)
            .Add(x => x.OnPick, pick => onPick?.Invoke(pick)));

    [Theory]
    [InlineData(Dentitions.Permanent, 32)]
    [InlineData(Dentitions.Primary, 20)]
    [InlineData(Dentitions.Mixed, 52)]
    public void DrawsFiveSurfacesAndALabel_PerTooth(string dentition, int teeth)
    {
        var cut = RenderChart(dentition, []);

        Assert.Equal(teeth * 5, cut.FindAll("polygon.surface").Count);
        Assert.Equal(teeth, cut.FindAll("g.tooth-label").Count);
        Assert.Contains($"0 0 ", cut.Find("svg").GetAttribute("viewBox"), StringComparison.Ordinal);
    }

    [Fact]
    public void FindingIsRed_DoneIsBlue()
    {
        var cut = RenderChart(Dentitions.Permanent,
        [
            new ToothMarkDto(16, "O", ToothConditionNames.Caries, MarkStatuses.Finding, null),
            new ToothMarkDto(26, "O", ToothConditionNames.Filling, MarkStatuses.Done, null),
        ]);

        Assert.Equal(OdontogramDrawing.FindingColor, cut.Find("polygon[data-tooth='16'][data-surface='O']").GetAttribute("fill"));
        Assert.Equal(OdontogramDrawing.DoneColor, cut.Find("polygon[data-tooth='26'][data-surface='O']").GetAttribute("fill"));
        Assert.Equal(OdontogramDrawing.HealthyFill, cut.Find("polygon[data-tooth='36'][data-surface='O']").GetAttribute("fill"));
    }

    [Fact]
    public void TappingASurface_PicksTheToothAndSurface()
    {
        (int, char?)? picked = null;
        var cut = RenderChart(Dentitions.Permanent, [], pick => picked = pick);

        cut.Find("polygon[data-tooth='46'][data-surface='M']").Click();

        Assert.Equal((46, 'M'), picked);
    }

    [Fact]
    public void TappingOrPressingEnterOnANumber_PicksTheWholeTooth()
    {
        var picks = new List<(int, char?)>();
        var cut = RenderChart(Dentitions.Primary, [], picks.Add);

        cut.Find("g.tooth-label[data-tooth='55']").Click();
        cut.Find("g.tooth-label[data-tooth='85']").KeyDown("Enter");

        Assert.Equal([(55, null), (85, null)], picks);
        Assert.Equal("Diente 55", cut.Find("g.tooth-label[data-tooth='55']").GetAttribute("aria-label"));
    }

    [Fact]
    public void ReadOnlyChart_IgnoresTaps_AndIsNotFocusable()
    {
        var picked = false;
        var cut = RenderChart(Dentitions.Permanent, [], _ => picked = true, readOnly: true);

        cut.Find("polygon[data-tooth='11'][data-surface='V']").Click();

        Assert.False(picked);
        Assert.Contains("read-only", cut.Find("svg").ClassList);
        Assert.False(cut.Find("g.tooth-label").HasAttribute("tabindex"));
    }

    [Fact]
    public void SelectedTooth_IsOutlined()
    {
        var cut = RenderChart(Dentitions.Permanent, [], selected: 21);

        Assert.Single(cut.FindAll($"polygon.overlay[stroke='{OdontogramDrawing.SelectedColor}']"));
        Assert.Equal("700", cut.Find("g.tooth-label[data-tooth='21'] text").GetAttribute("font-weight"));
    }

    [Fact]
    public void WholeToothMarks_AreDrawnOverTheTooth_WithoutCatchingTaps()
    {
        var cut = RenderChart(Dentitions.Permanent,
        [
            new ToothMarkDto(18, null, ToothConditionNames.Missing, MarkStatuses.Done, null),
            new ToothMarkDto(36, null, ToothConditionNames.Implant, MarkStatuses.Done, null),
        ]);

        Assert.Equal(OdontogramDrawing.AbsentFill, cut.Find("polygon[data-tooth='18'][data-surface='O']").GetAttribute("fill"));
        Assert.Contains(cut.FindAll("g.overlay text"), t => t.TextContent == "IMP");
        Assert.All(cut.FindAll("line"), l => Assert.Contains("overlay", l.ClassList));
    }
}
