using System.Globalization;
using System.Resources;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Dentology.Infrastructure.Pdf;

/// <summary>What a fiscal invoice shows. Times are the branch's local time; <c>Type</c> is the receipt type's enum name.</summary>
public sealed record InvoiceModel(
    string ClinicName,
    string? ClinicTaxId,
    string BranchName,
    string? BranchAddress,
    string? BranchPhone,
    string Ncf,
    string Type,
    DateOnly NcfExpiresOn,
    DateTime IssuedAt,
    string CustomerName,
    string? CustomerTaxId,
    string PatientName,
    string RecordNumber,
    IReadOnlyList<InvoiceModelLine> Lines,
    decimal Total,
    string? IssuedBy,
    DateTime? VoidedAt,
    string? VoidReason);

public sealed record InvoiceModelLine(string Code, string Name, int? Tooth, string? Surfaces, int Quantity, decimal UnitPrice, decimal Amount);

public interface IInvoiceRenderer
{
    /// <summary>The invoice as a PDF (A5).</summary>
    byte[] Render(InvoiceModel invoice);
}

/// <summary>
/// Fiscal invoices with QuestPDF. Dental services are shown as exempt from ITBIS (tax 0); the Spanish text lives in
/// InvoiceText.resx.
/// </summary>
public sealed class InvoiceRenderer : IInvoiceRenderer
{
    private static readonly ResourceManager Text = new("Dentology.Infrastructure.Pdf.InvoiceText", typeof(InvoiceRenderer).Assembly);
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("es-DO");

    static InvoiceRenderer() => QuestPDF.Settings.License = LicenseType.Community;

    public byte[] Render(InvoiceModel invoice)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A5);
            page.Margin(28);
            page.DefaultTextStyle(style => style.FontSize(10).FontColor("#1f2433"));
            page.Header().Element(header => Header(header, invoice));
            page.Content().PaddingVertical(14).Element(content => Content(content, invoice));
            page.Footer().AlignCenter().Text(Get("Footer")).FontSize(8).FontColor("#5f6676");
        })).GeneratePdf();
    }

    private static string Get(string key) => Text.GetString(key, CultureInfo.InvariantCulture) ?? key;

    private static string Fill(string key, object value)
        => Get(key).Replace("{0}", Convert.ToString(value, Culture), StringComparison.Ordinal);

    private static void Header(IContainer container, InvoiceModel invoice) => container.Row(row =>
    {
        row.RelativeItem().Column(column =>
        {
            column.Item().Text(invoice.ClinicName).Bold().FontSize(14);
            if (invoice.ClinicTaxId is { } taxId)
            {
                column.Item().Text(Fill("TaxId", taxId)).FontSize(9);
            }

            column.Item().Text(string.Join(" · ", new[] { invoice.BranchName, invoice.BranchAddress, invoice.BranchPhone }.Where(p => p is not null)))
                .FontSize(9).FontColor("#5f6676");
        });
        row.ConstantItem(170).AlignRight().Column(column =>
        {
            column.Item().AlignRight().Text(Get("Type_" + invoice.Type)).Bold().FontSize(11).FontColor("#4338ca");
            column.Item().AlignRight().Text(text =>
            {
                text.Span(Get("Ncf") + ": ").FontColor("#5f6676");
                text.Span(invoice.Ncf).SemiBold();
            });
            column.Item().AlignRight().DefaultTextStyle(style => style.FontSize(9)).Text(text =>
            {
                text.Span(Get("ValidUntil") + ": ").FontColor("#5f6676");
                text.Span(invoice.NcfExpiresOn.ToString("dd/MM/yyyy", Culture));
            });
            column.Item().AlignRight().Text(invoice.IssuedAt.ToString("d MMM yyyy, HH:mm", Culture)).FontSize(9);
        });
    });

    private static void Content(IContainer container, InvoiceModel invoice) => container.Column(column =>
    {
        column.Spacing(10);
        if (invoice.VoidedAt is { } voidedAt)
        {
            column.Item().Border(2).BorderColor("#b91c1c").Padding(6).Column(voided =>
            {
                voided.Item().AlignCenter().Text(Get("Voided")).Bold().FontSize(16).FontColor("#b91c1c");
                voided.Item().AlignCenter().Text(Fill("VoidedOn", voidedAt.ToString("d MMM yyyy, HH:mm", Culture))).FontSize(9);
                if (invoice.VoidReason is { } reason)
                {
                    voided.Item().AlignCenter().Text($"{Get("VoidReason")}: {reason}").FontSize(9);
                }
            });
        }

        column.Item().Background("#f5f6fa").Padding(8).Column(customer =>
        {
            customer.Item().Text(text =>
            {
                text.Span(Get("Customer") + ": ").FontColor("#5f6676");
                text.Span(invoice.CustomerName).SemiBold();
            });
            if (invoice.CustomerTaxId is { } taxId)
            {
                customer.Item().Text(text =>
                {
                    text.Span(Get("CustomerTaxId") + ": ").FontColor("#5f6676");
                    text.Span(taxId).SemiBold();
                });
            }

            customer.Item().DefaultTextStyle(style => style.FontSize(9)).Text(text =>
            {
                text.Span(Get("Patient") + ": ").FontColor("#5f6676");
                text.Span($"{invoice.PatientName} · {Get("Record")} {invoice.RecordNumber}");
            });
        });

        column.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn();
                columns.ConstantColumn(34);
                columns.ConstantColumn(72);
                columns.ConstantColumn(80);
            });
            table.Header(header =>
            {
                header.Cell().BorderBottom(1).BorderColor("#d5d8e1").PaddingBottom(4).Text(Get("Concept")).SemiBold();
                header.Cell().BorderBottom(1).BorderColor("#d5d8e1").PaddingBottom(4).AlignRight().Text(Get("Quantity")).SemiBold();
                header.Cell().BorderBottom(1).BorderColor("#d5d8e1").PaddingBottom(4).AlignRight().Text(Get("UnitPrice")).SemiBold();
                header.Cell().BorderBottom(1).BorderColor("#d5d8e1").PaddingBottom(4).AlignRight().Text(Get("Amount")).SemiBold();
            });
            foreach (var line in invoice.Lines)
            {
                var tooth = line.Tooth is { } number ? " · " + Fill("ToothValue", number) : string.Empty;
                tooth += line.Surfaces is { Length: > 0 } surfaces ? " " + surfaces : string.Empty;
                table.Cell().BorderBottom(1).BorderColor("#eceef3").PaddingVertical(4).Text($"{line.Code} {line.Name}{tooth}");
                table.Cell().BorderBottom(1).BorderColor("#eceef3").PaddingVertical(4).AlignRight().Text(line.Quantity.ToString(Culture));
                table.Cell().BorderBottom(1).BorderColor("#eceef3").PaddingVertical(4).AlignRight().Text(ReceiptRenderer.Money(line.UnitPrice));
                table.Cell().BorderBottom(1).BorderColor("#eceef3").PaddingVertical(4).AlignRight().Text(ReceiptRenderer.Money(line.Amount));
            }
        });

        column.Item().AlignRight().Width(220).Column(totals =>
        {
            Total(totals, Get("Subtotal"), invoice.Total, bold: false);
            Total(totals, Get("Itbis"), 0m, bold: false);
            totals.Item().AlignRight().Text(Get("ItbisExempt")).FontSize(8).FontColor("#5f6676");
            Total(totals, Get("Total"), invoice.Total, bold: true);
        });

        if (invoice.IssuedBy is { } cashier)
        {
            column.Item().Text(text =>
            {
                text.Span(Get("IssuedBy") + ": ").FontColor("#5f6676");
                text.Span(cashier);
            });
        }
    });

    private static void Total(ColumnDescriptor column, string label, decimal amount, bool bold) => column.Item().Row(row =>
    {
        var name = row.RelativeItem().Text(label);
        var value = row.ConstantItem(100).AlignRight().Text(ReceiptRenderer.Money(amount));
        if (bold)
        {
            name.Bold();
            value.Bold();
        }
    });
}
