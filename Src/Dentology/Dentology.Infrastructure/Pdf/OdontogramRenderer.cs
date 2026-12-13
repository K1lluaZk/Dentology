using System.Globalization;
using System.Resources;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Dentology.Infrastructure.Pdf;

/// <summary>
/// What the odontogram PDF shows. <c>ChartSvg</c> is the chart drawn by the application (the same drawing the
/// screen uses). Dentition, conditions and statuses are the API names; the renderer writes them in Spanish.
/// Times are the branch's local time.
/// </summary>
public sealed record OdontogramPdfModel(
    string ClinicName,
    string PatientName,
    string RecordNumber,
    int Version,
    DateTime? RecordedAt,
    string? RecordedBy,
    string Dentition,
    string? Note,
    string ChartSvg,
    IReadOnlyList<OdontogramPdfLine> Lines,
    DateTime PrintedAt);

/// <summary>One mark: condition and status by their API names ("Caries", "Finding").</summary>
public sealed record OdontogramPdfLine(int Tooth, string? Surfaces, string Condition, string Status, string? Note);

public interface IOdontogramRenderer
{
    /// <summary>The chart and its marks as a PDF (A4, landscape).</summary>
    byte[] Render(OdontogramPdfModel model);
}

/// <summary>Odontogram PDF with QuestPDF. The Spanish text lives in OdontogramText.resx.</summary>
public sealed class OdontogramRenderer : IOdontogramRenderer
{
    private static readonly ResourceManager Text = new("Dentology.Infrastructure.Pdf.OdontogramText", typeof(OdontogramRenderer).Assembly);
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("es-DO");
    private static readonly string[] Columns = ["Tooth", "Surfaces", "Condition", "Status", "Note"];

    static OdontogramRenderer() => QuestPDF.Settings.License = LicenseType.Community;

    public byte[] Render(OdontogramPdfModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(28);
            page.DefaultTextStyle(style => style.FontSize(9.5f).FontColor("#1f2433"));
            page.Header().Element(header => Header(header, model));
            page.Content().PaddingVertical(10).Element(content => Content(content, model));
            page.Footer().Row(row =>
            {
                row.RelativeItem().Text(Fill("Printed", model.PrintedAt.ToString("d MMM yyyy HH:mm", Culture))).FontSize(8).FontColor("#5f6676");
                row.AutoItem().Text(text =>
                {
                    text.DefaultTextStyle(style => style.FontSize(8).FontColor("#5f6676"));
                    text.CurrentPageNumber();
                    text.Span(" / ");
                    text.TotalPages();
                });
            });
        })).GeneratePdf();
    }

    private static string Get(string key) => Text.GetString(key, CultureInfo.InvariantCulture) ?? key;

    private static string Fill(string key, params object[] values) => string.Format(Culture, Get(key), values);

    private static void Header(IContainer container, OdontogramPdfModel model) => container.Column(column =>
    {
        column.Item().Row(row =>
        {
            row.RelativeItem().Column(left =>
            {
                left.Item().Text(model.ClinicName).FontSize(14).Bold();
                left.Item().Text(Get("Title")).FontSize(11).SemiBold().FontColor("#4f46e5");
            });
            row.RelativeItem().AlignRight().Column(right =>
            {
                right.Item().AlignRight().Text($"{model.PatientName} · {model.RecordNumber}").SemiBold();
                right.Item().AlignRight().Text(model.RecordedAt is { } at
                    ? Fill("VersionOn", model.Version, at.ToString("d MMM yyyy HH:mm", Culture), model.RecordedBy ?? "—")
                    : Get("NoVersion"));
                right.Item().AlignRight().Text(Fill("DentitionValue", Get("Dentition_" + model.Dentition))).FontColor("#5f6676");
            });
        });
        column.Item().PaddingTop(6).LineHorizontal(1).LineColor("#d5d8e1");
    });

    private static void Content(IContainer container, OdontogramPdfModel model) => container.Column(column =>
    {
        column.Spacing(10);
        column.Item().AlignCenter().MaxWidth(720).Svg(model.ChartSvg);
        column.Item().AlignCenter().Row(row =>
        {
            row.Spacing(6);
            row.AutoItem().AlignMiddle().Width(9).Height(9).Background("#d92d20");
            row.AutoItem().Text(Get("LegendFinding"));
            row.AutoItem().PaddingLeft(14).AlignMiddle().Width(9).Height(9).Background("#1d4ed8");
            row.AutoItem().Text(Get("LegendDone"));
        });
        if (model.Note is { } note)
        {
            column.Item().Text(Fill("NoteValue", note)).Italic();
        }

        if (model.Lines.Count == 0)
        {
            column.Item().Text(Get("NoMarks")).FontColor("#5f6676");
            return;
        }

        column.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(50);
                columns.ConstantColumn(70);
                columns.RelativeColumn(2);
                columns.ConstantColumn(90);
                columns.RelativeColumn(4);
            });
            table.Header(header =>
            {
                foreach (var key in Columns)
                {
                    header.Cell().BorderBottom(1).BorderColor("#d5d8e1").PaddingBottom(3).Text(Get(key)).SemiBold();
                }
            });
            foreach (var line in model.Lines)
            {
                var color = line.Status == "Finding" ? "#d92d20" : "#1d4ed8";
                table.Cell().BorderBottom(1).BorderColor("#eceef3").PaddingVertical(3).Text(line.Tooth.ToString(CultureInfo.InvariantCulture)).SemiBold();
                table.Cell().BorderBottom(1).BorderColor("#eceef3").PaddingVertical(3).Text(line.Surfaces ?? "—");
                table.Cell().BorderBottom(1).BorderColor("#eceef3").PaddingVertical(3).Text(Get("Condition_" + line.Condition));
                table.Cell().BorderBottom(1).BorderColor("#eceef3").PaddingVertical(3).Text(Get("Status_" + line.Status)).FontColor(color);
                table.Cell().BorderBottom(1).BorderColor("#eceef3").PaddingVertical(3).Text(line.Note ?? string.Empty);
            }
        });
    });
}
