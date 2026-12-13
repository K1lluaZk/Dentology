using Dentology.Contracts.Dtos.Clinical;
using Dentology.Contracts.Odontogram;

namespace Dentology.Client.Tests.Features.Clinical;

/// <summary>The shared drawing used by the screen and the PDF.</summary>
public class OdontogramDrawingTests
{
    [Fact]
    public void Permanent_ShowsThe32Teeth_InChartOrder()
    {
        var teeth = OdontogramDrawing.Teeth(Dentitions.Permanent);

        Assert.Equal(32, teeth.Count);
        Assert.Equal([18, 17, 16, 15, 14, 13, 12, 11, 21, 22], teeth.Take(10));
        Assert.Equal(48, teeth[16]);
        Assert.Equal(38, teeth[^1]);
    }

    [Fact]
    public void Primary_Shows20_AndMixed52()
    {
        Assert.Equal(20, OdontogramDrawing.Teeth(Dentitions.Primary).Count);
        Assert.Equal(52, OdontogramDrawing.Teeth(Dentitions.Mixed).Count);
        Assert.True(OdontogramDrawing.Height(Dentitions.Mixed) > OdontogramDrawing.Height(Dentitions.Permanent));
    }

    [Fact]
    public void PrimaryTeeth_SitUnderThePermanentIncisorsAndCanines()
    {
        var slots = OdontogramDrawing.Slots(Dentitions.Mixed).ToDictionary(s => s.Tooth);

        Assert.Equal(slots[13].X, slots[53].X);
        Assert.Equal(slots[11].X, slots[51].X);
        Assert.Equal(slots[83].X, slots[43].X);
        Assert.True(slots[51].Y > slots[11].Y);
        Assert.True(slots[41].Y > slots[81].Y);
        Assert.True(slots[11].X < slots[21].X);
    }

    [Theory]
    [InlineData(16, "top", 'V')]
    [InlineData(16, "bottom", 'L')]
    [InlineData(16, "right", 'M')]
    [InlineData(16, "left", 'D')]
    [InlineData(26, "left", 'M')]
    [InlineData(36, "top", 'L')]
    [InlineData(36, "bottom", 'V')]
    [InlineData(36, "left", 'M')]
    [InlineData(46, "right", 'M')]
    [InlineData(55, "top", 'V')]
    [InlineData(75, "left", 'M')]
    [InlineData(46, "center", 'O')]
    public void Surfaces_FaceTheRightWay(int tooth, string part, char surface)
        => Assert.Equal(surface, OdontogramDrawing.SurfaceAt(tooth, part));

    [Fact]
    public void EveryToothHasFiveTappableSurfaces()
    {
        var shapes = OdontogramDrawing.Draw(Dentitions.Permanent, []);

        var surfaces = shapes.OfType<PolygonShape>().Where(p => p.Tooth is not null).ToList();
        Assert.Equal(32 * 5, surfaces.Count);
        Assert.Equal("MODVL".Order(), surfaces.Where(p => p.Tooth == 46).Select(p => p.Surface!.Value).Order());
        Assert.All(surfaces, p => Assert.Equal(OdontogramDrawing.HealthyFill, p.Fill));
    }

    [Fact]
    public void Findings_AreRed_DoneWorkBlue_AndFindingsWinOnTheSameSurface()
    {
        ToothMarkDto[] marks =
        [
            new(46, "MO", ToothConditionNames.Filling, MarkStatuses.Done, null),
            new(46, "O", ToothConditionNames.Caries, MarkStatuses.Finding, null),
        ];

        var tooth = OdontogramDrawing.Draw(Dentitions.Permanent, marks).OfType<PolygonShape>().Where(p => p.Tooth == 46).ToDictionary(p => p.Surface!.Value);

        Assert.Equal(OdontogramDrawing.FindingColor, tooth['O'].Fill);
        Assert.Equal(OdontogramDrawing.DoneColor, tooth['M'].Fill);
        Assert.Equal(OdontogramDrawing.HealthyFill, tooth['D'].Fill);
    }

    [Fact]
    public void WholeToothConditions_DrawSymbols()
    {
        ToothMarkDto[] marks =
        [
            new(36, null, ToothConditionNames.Missing, MarkStatuses.Done, null),
            new(11, null, ToothConditionNames.Crown, MarkStatuses.Done, null),
            new(48, null, ToothConditionNames.Extraction, MarkStatuses.Finding, null),
        ];

        var shapes = OdontogramDrawing.Draw(Dentitions.Permanent, marks);

        Assert.Single(shapes.OfType<CircleShape>());
        Assert.Equal(2, shapes.OfType<LineShape>().Count(l => l.Stroke == OdontogramDrawing.FindingColor));
        Assert.Equal(2, shapes.OfType<LineShape>().Count(l => l.Stroke == OdontogramDrawing.DoneColor));
        Assert.All(shapes.OfType<PolygonShape>().Where(p => p.Tooth == 36), p => Assert.Equal(OdontogramDrawing.AbsentFill, p.Fill));
    }

    [Fact]
    public void TheSelectedTooth_IsOutlined()
    {
        var shapes = OdontogramDrawing.Draw(Dentitions.Permanent, [], selectedTooth: 21);

        Assert.Single(shapes.OfType<PolygonShape>(), p => p.Stroke == OdontogramDrawing.SelectedColor);
        Assert.Contains(shapes.OfType<TextShape>(), t => t is { Text: "21", Bold: true });
    }

    [Fact]
    public void Svg_IsAStandaloneDocument()
    {
        var svg = OdontogramSvg.Write(
            OdontogramDrawing.Draw(Dentitions.Permanent, [new(46, "O", ToothConditionNames.Caries, MarkStatuses.Finding, null)]),
            OdontogramDrawing.Width,
            OdontogramDrawing.Height(Dentitions.Permanent));

        Assert.StartsWith("<svg xmlns=\"http://www.w3.org/2000/svg\"", svg, StringComparison.Ordinal);
        Assert.EndsWith("</svg>", svg, StringComparison.Ordinal);
        Assert.Contains(OdontogramDrawing.FindingColor, svg, StringComparison.Ordinal);
        Assert.Contains(">46</text>", svg, StringComparison.Ordinal);
    }
}
