using System.Globalization;
using System.Resources;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Dentology.Infrastructure.Pdf;

/// <summary>What a payment receipt shows. Times are the branch's local time; <c>Method</c> is the enum name.</summary>
public sealed record ReceiptModel(
    string ClinicName,
    string? ClinicTaxId,
    string BranchName,
    string? BranchAddress,
    string? BranchPhone,
    string Number,
    DateTime PaidAt,
    string PatientName,
    string RecordNumber,
    IReadOnlyList<ReceiptLine> Lines,
    decimal Amount,
    string Method,
    string? Reference,
    string? Note,
    string? ReceivedBy,
    decimal BalanceAfter)
{
    /// <summary>Set when the payment was voided: the receipt is stamped ANULADO with the reason.</summary>
    public string? VoidReason { get; init; }

    /// <summary>The NCF of the invoice issued with the payment, if any.</summary>
    public string? InvoiceNcf { get; init; }
}

public sealed record ReceiptLine(string Code, string Name, int? Tooth, string? Surfaces, decimal Amount);

public interface IReceiptRenderer
{
    /// <summary>The receipt as a PDF (A5).</summary>
    byte[] Render(ReceiptModel receipt);
}

/// <summary>Payment receipts with QuestPDF. The Spanish text lives in ReceiptText.resx.</summary>
public sealed class ReceiptRenderer : IReceiptRenderer
{
    private static readonly ResourceManager Text = new("Dentology.Infrastructure.Pdf.ReceiptText", typeof(ReceiptRenderer).Assembly);
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("es-DO");

    static ReceiptRenderer() => QuestPDF.Settings.License = LicenseType.Community;

    public byte[] Render(ReceiptModel receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A5);
            page.Margin(28);
            page.DefaultTextStyle(style => style.FontSize(10).FontColor("#1f2433"));
            page.Header().Element(header => Header(header, receipt));
            page.Content().PaddingVertical(14).Element(content => Content(content, receipt));
            page.Footer().AlignCenter().Text(Get("Footer")).FontSize(8).FontColor("#5f6676");
        })).GeneratePdf();
    }

    public static string Money(decimal amount) => "RD$ " + amount.ToString("#,##0.00", CultureInfo.InvariantCulture);

    private static string Get(string key) => Text.GetString(key, CultureInfo.InvariantCulture) ?? key;

    /// <summary>A text with one "{0}" placeholder.</summary>
    private static string Fill(string key, object value)
        => Get(key).Replace("{0}", Convert.ToString(value, Culture), StringComparison.Ordinal);

    private static void Header(IContainer container, ReceiptModel receipt) => container.Row(row =>
    {
        row.RelativeItem().Column(column =>
        {
            column.Item().Text(receipt.ClinicName).Bold().FontSize(14);
            if (receipt.ClinicTaxId is { } taxId)
            {
                column.Item().Text(Fill("TaxId", taxId)).FontSize(9);
            }

            column.Item().Text(string.Join(" · ", new[] { receipt.BranchName, receipt.BranchAddress, receipt.BranchPhone }.Where(p => p is not null)))
                .FontSize(9).FontColor("#5f6676");
        });
        row.ConstantItem(150).AlignRight().Column(column =>
        {
            column.Item().AlignRight().Text(Get("Title")).Bold().FontSize(12).FontColor("#4338ca");
            column.Item().AlignRight().Text(Fill("Number", receipt.Number)).SemiBold();
            column.Item().AlignRight().Text(receipt.PaidAt.ToString("d MMM yyyy, HH:mm", Culture)).FontSize(9);
        });
    });

    private static void Content(IContainer container, ReceiptModel receipt) => container.Column(column =>
    {
        column.Spacing(10);
        if (receipt.VoidReason is { } voidReason)
        {
            column.Item().Border(2).BorderColor("#b91c1c").Padding(6).Column(voided =>
            {
                voided.Item().AlignCenter().Text(Get("Voided")).Bold().FontSize(16).FontColor("#b91c1c");
                voided.Item().AlignCenter().Text($"{Get("VoidReason")}: {voidReason}").FontSize(9);
            });
        }

        column.Item().Background("#f5f6fa").Padding(8).Row(row =>
        {
            row.RelativeItem().Text(text =>
            {
                text.Span(Get("Patient") + ": ").FontColor("#5f6676");
                text.Span(receipt.PatientName).SemiBold();
            });
            row.ConstantItem(130).AlignRight().Text(text =>
            {
                text.Span(Get("Record") + ": ").FontColor("#5f6676");
                text.Span(receipt.RecordNumber).SemiBold();
            });
        });

        column.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn();
                columns.ConstantColumn(90);
            });
            table.Header(header =>
            {
                header.Cell().BorderBottom(1).BorderColor("#d5d8e1").PaddingBottom(4).Text(Get("Concept")).SemiBold();
                header.Cell().BorderBottom(1).BorderColor("#d5d8e1").PaddingBottom(4).AlignRight().Text(Get("Amount")).SemiBold();
            });
            foreach (var line in receipt.Lines)
            {
                var tooth = line.Tooth is { } number ? " · " + Fill("ToothValue", number) : string.Empty;
                tooth += line.Surfaces is { Length: > 0 } surfaces ? " " + surfaces : string.Empty;
                table.Cell().BorderBottom(1).BorderColor("#eceef3").PaddingVertical(4).Text($"{line.Code} {line.Name}{tooth}");
                table.Cell().BorderBottom(1).BorderColor("#eceef3").PaddingVertical(4).AlignRight().Text(Money(line.Amount));
            }

            table.Cell().PaddingTop(6).Text(Get("Total")).Bold();
            table.Cell().PaddingTop(6).AlignRight().Text(Money(receipt.Amount)).Bold();
        });

        column.Item().Text(text =>
        {
            text.Span(Get("Method") + ": ").FontColor("#5f6676");
            text.Span(Get("Method_" + receipt.Method));
            if (receipt.Reference is { } reference)
            {
                text.Span(" · " + Get("Reference") + ": ").FontColor("#5f6676");
                text.Span(reference);
            }
        });
        if (receipt.Note is { } note)
        {
            column.Item().Text(text =>
            {
                text.Span(Get("Note") + ": ").FontColor("#5f6676");
                text.Span(note);
            });
        }

        column.Item().Border(1).BorderColor("#d5d8e1").Padding(8).Row(row =>
        {
            row.RelativeItem().Text(Get("BalanceAfter"));
            row.ConstantItem(100).AlignRight().Text(Money(receipt.BalanceAfter)).Bold();
        });
        if (receipt.InvoiceNcf is { } ncf)
        {
            column.Item().Text(Fill("InvoiceNcf", ncf)).SemiBold();
        }

        if (receipt.ReceivedBy is { } cashier)
        {
            column.Item().Text(text =>
            {
                text.Span(Get("ReceivedBy") + ": ").FontColor("#5f6676");
                text.Span(cashier);
            });
        }
    });
}
