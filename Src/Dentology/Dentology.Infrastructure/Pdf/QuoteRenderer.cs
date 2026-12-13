using System.Globalization;
using System.Resources;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Dentology.Infrastructure.Pdf;

/// <summary>
/// What a treatment-plan quote shows. Statuses are the API names ("Draft", "Approved"…); the renderer writes them
/// in Spanish. Times are the branch's local time; amounts in DOP.
/// </summary>
public sealed record QuotePdfModel(
    string ClinicName,
    string? ClinicTaxId,
    string BranchName,
    string PatientName,
    string RecordNumber,
    string PlanNumber,
    string? Title,
    string Status,
    string DentistName,
    DateTime CreatedAt,
    DateTime? DecidedAt,
    string? DecisionNote,
    IReadOnlyList<QuotePdfPhase> Phases,
    decimal Total,
    decimal ApprovedTotal,
    DateTime PrintedAt);

/// <summary>A phase; <c>Name</c> null shows as "Fase {Number}".</summary>
public sealed record QuotePdfPhase(int Number, string? Name, IReadOnlyList<QuotePdfLine> Lines)
{
    public decimal Subtotal => Lines.Sum(l => l.Amount);
}

/// <summary>An item; <c>Status</c> is "Proposed", "Approved", "Declined" or "Done".</summary>
public sealed record QuotePdfLine(string Code, string Name, int? Tooth, string? Surfaces, int Quantity, decimal UnitPrice, decimal Amount, string Status, string? Note);

public interface IQuoteRenderer
{
    /// <summary>The plan's quote as a PDF (A4, portrait), with signature lines.</summary>
    byte[] Render(QuotePdfModel model);
}

/// <summary>Treatment-plan quote with QuestPDF. The Spanish text lives in QuoteText.resx.</summary>
public sealed class QuoteRenderer : IQuoteRenderer
{
    public const int ValidDays = 30;

    private static readonly ResourceManager Text = new("Dentology.Infrastructure.Pdf.QuoteText", typeof(QuoteRenderer).Assembly);
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("es-DO");
    private static readonly string[] Columns = ["Code", "Procedure", "Tooth", "Quantity", "UnitPrice", "Amount"];

    static QuoteRenderer() => QuestPDF.Settings.License = LicenseType.Community;

    public byte[] Render(QuotePdfModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(32);
            page.DefaultTextStyle(style => style.FontSize(9.5f).FontColor("#1f2433"));
            page.Header().Element(header => Header(header, model));
            page.Content().PaddingVertical(12).Element(content => Content(content, model));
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

    public static string Money(decimal amount) => ReceiptRenderer.Money(amount);

    private static string Get(string key) => Text.GetString(key, CultureInfo.InvariantCulture) ?? key;

    private static string Fill(string key, params object[] values) => string.Format(Culture, Get(key), values);

    private static void Header(IContainer container, QuotePdfModel model) => container.Column(column =>
    {
        column.Item().Row(row =>
        {
            row.RelativeItem().Column(left =>
            {
                left.Item().Text(model.ClinicName).FontSize(14).Bold();
                if (model.ClinicTaxId is { } taxId)
                {
                    left.Item().Text(Fill("TaxId", taxId)).FontColor("#5f6676");
                }

                left.Item().Text(model.BranchName).FontColor("#5f6676");
            });
            row.RelativeItem().AlignRight().Column(right =>
            {
                right.Item().AlignRight().Text(Get("Title")).FontSize(12).SemiBold().FontColor("#4f46e5");
                right.Item().AlignRight().Text(model.PlanNumber).SemiBold();
                right.Item().AlignRight().Text(Fill("Date", model.CreatedAt.ToString("d MMM yyyy", Culture)));
                right.Item().AlignRight().Text(Get("Status_" + model.Status)).FontColor(StatusColor(model.Status));
            });
        });
        column.Item().PaddingTop(8).LineHorizontal(1).LineColor("#d5d8e1");
        column.Item().PaddingTop(6).Row(row =>
        {
            row.RelativeItem().Text(text =>
            {
                text.Span(Get("Patient")).SemiBold();
                text.Span($" {model.PatientName} · {model.RecordNumber}");
            });
            row.RelativeItem().AlignRight().Text(text =>
            {
                text.Span(Get("Dentist")).SemiBold();
                text.Span(" " + model.DentistName);
            });
        });
        if (model.Title is { } title)
        {
            column.Item().PaddingTop(4).Text(title).FontSize(11).SemiBold();
        }
    });

    private static void Content(IContainer container, QuotePdfModel model) => container.Column(column =>
    {
        column.Spacing(12);
        foreach (var phase in model.Phases)
        {
            column.Item().Element(item => Phase(item, phase));
        }

        column.Item().AlignRight().Width(260).Column(totals =>
        {
            totals.Item().Row(row =>
            {
                row.RelativeItem().Text(Get("Total")).Bold();
                row.AutoItem().Text(Money(model.Total)).Bold();
            });
            if (model.Status is "Approved" or "PartiallyApproved" or "Completed")
            {
                totals.Item().Row(row =>
                {
                    row.RelativeItem().Text(Get("ApprovedTotal")).SemiBold().FontColor("#1d7a46");
                    row.AutoItem().Text(Money(model.ApprovedTotal)).SemiBold().FontColor("#1d7a46");
                });
            }
        });

        if (model.DecidedAt is { } decided)
        {
            column.Item().Text(Fill("Decided_" + model.Status, decided.ToString("d MMM yyyy HH:mm", Culture))).SemiBold();
        }

        if (model.DecisionNote is { } note)
        {
            column.Item().Text(Fill("DecisionNote", note)).Italic();
        }

        column.Item().Text(Fill("Terms", ValidDays)).FontSize(8.5f).FontColor("#5f6676");
        column.Item().PaddingTop(36).Row(row =>
        {
            row.RelativeItem().Column(sign =>
            {
                sign.Item().LineHorizontal(0.8f).LineColor("#1f2433");
                sign.Item().PaddingTop(3).Text(Get("PatientSignature")).FontSize(8.5f);
            });
            row.ConstantItem(40);
            row.RelativeItem().Column(sign =>
            {
                sign.Item().LineHorizontal(0.8f).LineColor("#1f2433");
                sign.Item().PaddingTop(3).Text(Fill("DentistSignature", model.DentistName)).FontSize(8.5f);
            });
        });
    });

    private static void Phase(IContainer container, QuotePdfPhase phase) => container.Column(column =>
    {
        column.Item().Text(phase.Name is { } name ? Fill("PhaseNamed", phase.Number, name) : Fill("Phase", phase.Number))
            .FontSize(10.5f).SemiBold().FontColor("#4f46e5");
        if (phase.Lines.Count == 0)
        {
            column.Item().Text(Get("NoItems")).FontColor("#5f6676");
            return;
        }

        column.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(56);
                columns.RelativeColumn(4);
                columns.ConstantColumn(62);
                columns.ConstantColumn(36);
                columns.ConstantColumn(72);
                columns.ConstantColumn(78);
            });
            table.Header(header =>
            {
                for (var i = 0; i < Columns.Length; i++)
                {
                    var cell = header.Cell().BorderBottom(1).BorderColor("#d5d8e1").PaddingBottom(3);
                    (i >= 3 ? cell.AlignRight() : cell).Text(Get(Columns[i])).SemiBold();
                }
            });
            foreach (var line in phase.Lines)
            {
                var declined = line.Status == "Declined";
                var color = declined ? "#98a2b3" : "#1f2433";
                Cell(table).Text(line.Code).FontColor(color);
                Cell(table).Column(name =>
                {
                    name.Item().Text(line.Name).FontColor(color);
                    if (declined)
                    {
                        name.Item().Text(Get("Declined")).FontSize(8).FontColor("#b42318");
                    }
                    else if (line.Status == "Done")
                    {
                        name.Item().Text(Get("Done")).FontSize(8).FontColor("#2563eb");
                    }

                    if (line.Note is { } note)
                    {
                        name.Item().Text(note).FontSize(8).FontColor("#5f6676");
                    }
                });
                Cell(table).Text(line.Tooth is { } tooth ? $"{tooth}{(line.Surfaces is { } s ? " " + s : string.Empty)}" : "—").FontColor(color);
                Cell(table).AlignRight().Text(line.Quantity.ToString(CultureInfo.InvariantCulture)).FontColor(color);
                Cell(table).AlignRight().Text(Money(line.UnitPrice)).FontColor(color);
                Cell(table).AlignRight().Text(Money(line.Amount)).FontColor(color);
            }

            table.Cell().ColumnSpan(5).PaddingTop(4).AlignRight().Text(Get("Subtotal")).SemiBold();
            table.Cell().PaddingTop(4).AlignRight().Text(Money(phase.Subtotal)).SemiBold();
        });
    });

    private static IContainer Cell(TableDescriptor table)
        => table.Cell().BorderBottom(1).BorderColor("#eceef3").PaddingVertical(3);

    private static string StatusColor(string status) => status switch
    {
        "Approved" or "PartiallyApproved" => "#1d7a46",
        "Completed" => "#2563eb",
        "Rejected" or "Cancelled" => "#b42318",
        _ => "#5f6676",
    };
}
