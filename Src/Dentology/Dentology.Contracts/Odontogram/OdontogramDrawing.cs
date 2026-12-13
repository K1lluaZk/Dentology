using System.Globalization;
using Dentology.Contracts.Dtos.Clinical;

namespace Dentology.Contracts.Odontogram;

/// <summary>Something to draw on the chart. Shapes with a <c>Tooth</c> (and <c>Surface</c>) can be tapped.</summary>
public abstract record OdontogramShape(int? Tooth, char? Surface);

/// <summary>A filled polygon; <c>Points</c> in SVG "x,y x,y …" form.</summary>
public sealed record PolygonShape(string Points, string Fill, string Stroke, double StrokeWidth, double Opacity, int? Tooth, char? Surface)
    : OdontogramShape(Tooth, Surface);

public sealed record LineShape(double X1, double Y1, double X2, double Y2, string Stroke, double StrokeWidth)
    : OdontogramShape(null, null);

public sealed record CircleShape(double Cx, double Cy, double R, string Stroke, double StrokeWidth)
    : OdontogramShape(null, null);

public sealed record TextShape(double X, double Y, string Text, double Size, string Fill, bool Bold, int? Tooth)
    : OdontogramShape(Tooth, null);

/// <summary>Where a tooth sits on the chart: its box's top-left corner and whether it is an upper tooth.</summary>
public sealed record ToothSlot(int Tooth, double X, double Y, bool Upper);

/// <summary>
/// The odontogram chart as shapes, shared by the interactive SVG in the client and the PDF on the server so both
/// draw the same chart. Viewed from the front: the patient's right on the viewer's left, upper teeth on top.
/// Each tooth is a square split into five surfaces: occlusal in the middle, vestibular towards the lips, lingual
/// / palatal towards the tongue, mesial towards the midline and distal away from it.
/// </summary>
public static class OdontogramDrawing
{
    public const string FindingColor = "#d92d20";
    public const string DoneColor = "#1d4ed8";
    public const string HealthyFill = "#ffffff";
    public const string AbsentFill = "#eaecf0";
    public const string OutlineColor = "#98a2b3";
    public const string LabelColor = "#475467";
    public const string SelectedColor = "#f79009";

    public const double Box = 32;
    private const double Inner = 10;
    private const double Cell = 44;
    private const double Pad = 8;
    private const double MidGap = 16;
    private const double RowHeight = 58;
    private const double ArchGap = 18;

    private static readonly int[] UpperPermanent = [18, 17, 16, 15, 14, 13, 12, 11, 21, 22, 23, 24, 25, 26, 27, 28];
    private static readonly int[] LowerPermanent = [48, 47, 46, 45, 44, 43, 42, 41, 31, 32, 33, 34, 35, 36, 37, 38];
    private static readonly int[] UpperPrimary = [55, 54, 53, 52, 51, 61, 62, 63, 64, 65];
    private static readonly int[] LowerPrimary = [85, 84, 83, 82, 81, 71, 72, 73, 74, 75];

    public static double Width => (Pad * 2) + MidGap + (16 * Cell);

    public static double Height(string dentition)
        => (Rows(dentition).Count * RowHeight) + ArchGap + (Pad * 2);

    /// <summary>The teeth shown for a dentition, in chart order (upper rows first).</summary>
    public static IReadOnlyList<int> Teeth(string dentition) => [.. Rows(dentition).SelectMany(r => r.Teeth)];

    /// <summary>Every tooth's box.</summary>
    public static IReadOnlyList<ToothSlot> Slots(string dentition)
    {
        var slots = new List<ToothSlot>();
        var y = Pad;
        var rows = Rows(dentition);
        for (var r = 0; r < rows.Count; r++)
        {
            var (teeth, upper) = rows[r];
            if (r > 0 && !upper && rows[r - 1].Upper)
            {
                y += ArchGap;
            }

            var boxY = upper ? y + 20 : y + 4;
            var half = teeth.Count / 2;
            for (var i = 0; i < teeth.Count; i++)
            {
                // Primary rows (5 a side) sit next to the midline, under the permanent incisors and canines.
                var column = i < half ? 8 - half + i : 8 + (i - half);
                var x = Pad + (column * Cell) + (column >= 8 ? MidGap : 0) + ((Cell - Box) / 2);
                slots.Add(new ToothSlot(teeth[i], x, boxY, upper));
            }

            y += RowHeight;
        }

        return slots;
    }

    /// <summary>Which surface each part of a tooth's square is, by quadrant.</summary>
    public static char SurfaceAt(int tooth, string part)
    {
        var quadrant = tooth / 10;
        var upper = quadrant is 1 or 2 or 5 or 6;
        var mesialOnTheRight = quadrant is 1 or 4 or 5 or 8;
        return part switch
        {
            "top" => upper ? 'V' : 'L',
            "bottom" => upper ? 'L' : 'V',
            "left" => mesialOnTheRight ? 'D' : 'M',
            "right" => mesialOnTheRight ? 'M' : 'D',
            _ => 'O',
        };
    }

    /// <summary>The chart with the marks drawn, and an outline around the selected tooth.</summary>
    public static IReadOnlyList<OdontogramShape> Draw(string dentition, IReadOnlyList<ToothMarkDto> marks, int? selectedTooth = null)
    {
        ArgumentNullException.ThrowIfNull(marks);
        var shapes = new List<OdontogramShape>();
        var slots = Slots(dentition);
        var byTooth = marks.ToLookup(m => m.Tooth);
        var midX = Pad + (8 * Cell) + (MidGap / 2);
        var top = Pad;
        var bottom = Height(dentition) - Pad;
        shapes.Add(new LineShape(midX, top, midX, bottom, AbsentFill, 1));

        foreach (var slot in slots)
        {
            var toothMarks = byTooth[slot.Tooth].ToList();
            DrawTooth(shapes, slot, toothMarks);
            var labelY = slot.Upper ? slot.Y - 8 : slot.Y + Box + 16;
            var selected = slot.Tooth == selectedTooth;
            shapes.Add(new TextShape(slot.X + (Box / 2), labelY, Number(slot.Tooth), 11, selected ? SelectedColor : LabelColor, selected, slot.Tooth));
            if (selected)
            {
                shapes.Add(new PolygonShape(Rect(slot.X - 4, slot.Y - 4, Box + 8, Box + 8), "none", SelectedColor, 2.5, 1, null, null));
            }
        }

        return shapes;
    }

    private static void DrawTooth(List<OdontogramShape> shapes, ToothSlot slot, List<ToothMarkDto> marks)
    {
        var (x, y) = (slot.X, slot.Y);
        var absent = marks.Any(m => m.Condition is ToothConditionNames.Missing);
        foreach (var (part, points) in Parts(x, y))
        {
            var surface = SurfaceAt(slot.Tooth, part);
            var (fill, opacity) = absent ? (AbsentFill, 1d) : SurfaceFill(marks, surface);
            shapes.Add(new PolygonShape(points, fill, OutlineColor, 1, opacity, slot.Tooth, surface));
        }

        foreach (var mark in marks.Where(m => m.Surfaces is null))
        {
            var color = Color(mark.Status);
            var (cx, cy) = (x + (Box / 2), y + (Box / 2));
            var rootEnd = slot.Upper ? y - 10 : y + Box + 10;
            switch (mark.Condition)
            {
                case ToothConditionNames.Missing or ToothConditionNames.Extraction:
                    shapes.Add(new LineShape(x - 3, y - 3, x + Box + 3, y + Box + 3, color, 2.5));
                    shapes.Add(new LineShape(x + Box + 3, y - 3, x - 3, y + Box + 3, color, 2.5));
                    break;
                case ToothConditionNames.Crown:
                    shapes.Add(new CircleShape(cx, cy, (Box / 2) + 3, color, 2.2));
                    break;
                case ToothConditionNames.RootCanal:
                    shapes.Add(new LineShape(cx, rootEnd, cx, cy, color, 3));
                    break;
                case ToothConditionNames.Implant:
                    shapes.Add(new LineShape(cx - 5, rootEnd, cx + 5, rootEnd, color, 2.5));
                    shapes.Add(new LineShape(cx, rootEnd, cx, slot.Upper ? y : y + Box, color, 2.5));
                    shapes.Add(new TextShape(cx, cy + 3.5, "IMP", 9, color, true, slot.Tooth));
                    break;
                case ToothConditionNames.Fracture:
                    shapes.Add(new LineShape(x + 4, y + 6, x + 14, y + 18, color, 2.2));
                    shapes.Add(new LineShape(x + 14, y + 18, x + 20, y + 12, color, 2.2));
                    shapes.Add(new LineShape(x + 20, y + 12, x + 28, y + 26, color, 2.2));
                    break;
                default:
                    shapes.Add(new TextShape(x + Box - 3, y + 10, "*", 12, color, true, slot.Tooth));
                    break;
            }
        }
    }

    /// <summary>Findings (red) show over done work (blue); a sealant alone is a lighter blue.</summary>
    private static (string Fill, double Opacity) SurfaceFill(List<ToothMarkDto> marks, char surface)
    {
        var on = marks.Where(m => m.Surfaces?.Contains(surface, StringComparison.Ordinal) == true).ToList();
        if (on.Count == 0)
        {
            return (HealthyFill, 1);
        }

        if (on.Any(m => m.Status == MarkStatuses.Finding))
        {
            return (FindingColor, on.All(m => m.Condition == ToothConditionNames.Sealant) ? 0.45 : 1);
        }

        return (DoneColor, on.All(m => m.Condition == ToothConditionNames.Sealant) ? 0.45 : 1);
    }

    public static string Color(string status) => status == MarkStatuses.Finding ? FindingColor : DoneColor;

    private static IEnumerable<(string Part, string Points)> Parts(double x, double y)
    {
        var (a, b) = (Inner, Box - Inner);
        yield return ("top", Points(x, y, (0, 0), (Box, 0), (b, a), (a, a)));
        yield return ("right", Points(x, y, (Box, 0), (Box, Box), (b, b), (b, a)));
        yield return ("bottom", Points(x, y, (a, b), (b, b), (Box, Box), (0, Box)));
        yield return ("left", Points(x, y, (0, 0), (a, a), (a, b), (0, Box)));
        yield return ("center", Points(x, y, (a, a), (b, a), (b, b), (a, b)));
    }

    private static string Rect(double x, double y, double width, double height)
        => Points(x, y, (0, 0), (width, 0), (width, height), (0, height));

    private static string Points(double x, double y, params (double X, double Y)[] corners)
        => string.Join(' ', corners.Select(c => $"{Number(x + c.X)},{Number(y + c.Y)}"));

    private static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static List<(IReadOnlyList<int> Teeth, bool Upper)> Rows(string dentition) => dentition switch
    {
        Dentitions.Primary => [(UpperPrimary, true), (LowerPrimary, false)],
        Dentitions.Mixed => [(UpperPermanent, true), (UpperPrimary, true), (LowerPrimary, false), (LowerPermanent, false)],
        _ => [(UpperPermanent, true), (LowerPermanent, false)],
    };
}

/// <summary>Writes the chart's shapes as a standalone SVG document (for the PDF).</summary>
public static class OdontogramSvg
{
    public static string Write(IReadOnlyList<OdontogramShape> shapes, double width, double height)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        var svg = new System.Text.StringBuilder();
        svg.Append(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {N(width)} {N(height)}\" width=\"{N(width)}\" height=\"{N(height)}\">");
        foreach (var shape in shapes)
        {
            svg.Append(shape switch
            {
                PolygonShape p => $"<polygon points=\"{p.Points}\" fill=\"{p.Fill}\" fill-opacity=\"{N(p.Opacity)}\" stroke=\"{p.Stroke}\" stroke-width=\"{N(p.StrokeWidth)}\"/>",
                LineShape l => $"<line x1=\"{N(l.X1)}\" y1=\"{N(l.Y1)}\" x2=\"{N(l.X2)}\" y2=\"{N(l.Y2)}\" stroke=\"{l.Stroke}\" stroke-width=\"{N(l.StrokeWidth)}\" stroke-linecap=\"round\"/>",
                CircleShape c => $"<circle cx=\"{N(c.Cx)}\" cy=\"{N(c.Cy)}\" r=\"{N(c.R)}\" fill=\"none\" stroke=\"{c.Stroke}\" stroke-width=\"{N(c.StrokeWidth)}\"/>",
                TextShape t => $"<text x=\"{N(t.X)}\" y=\"{N(t.Y)}\" font-family=\"Helvetica, Arial, sans-serif\" font-size=\"{N(t.Size)}\" text-anchor=\"middle\" fill=\"{t.Fill}\"{(t.Bold ? " font-weight=\"bold\"" : null)}>{System.Security.SecurityElement.Escape(t.Text)}</text>",
                _ => string.Empty,
            });
        }

        return svg.Append("</svg>").ToString();
    }

    private static string N(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
