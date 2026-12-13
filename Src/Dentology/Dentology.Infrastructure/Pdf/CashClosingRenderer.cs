using System.Globalization;
using System.Resources;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Dentology.Infrastructure.Pdf;

/// <summary>
/// A cashier's shift report (formal cash closing). Times are the branch's local time; methods are enum names.
/// Totals leave voided payments out; voided ones are listed apart.
/// </summary>
public sealed record CashClosingModel(
    string ClinicName,
    string BranchName,
    string? Cashier,
    DateTime OpenedAt,
    DateTime? ClosedAt,
    string? ClosedBy,
    decimal OpeningFloat,
    IReadOnlyList<CashClosingMethod> ByMethod,
    decimal TotalCollected,
    decimal CashPayments,
    decimal ExpectedCash,
    decimal? CountedCash,
    decimal? Difference,
    string? Notes,
    IReadOnlyList<CashClosingPayment> Payments,
    IReadOnlyList<CashClosingInvoice> Invoices,
    DateTime PrintedAt);

public sealed record CashClosingMethod(string Method, int Count, decimal Amount);

public sealed record CashClosingPayment(string Number, DateTime PaidAt, string PatientName, string Method, decimal Amount, string? VoidReason)
{
    public bool IsVoided => VoidReason is not null;
}

public sealed record CashClosingInvoice(string Ncf, DateTime IssuedAt, string CustomerName, decimal Total, bool IsVoided);

public interface ICashClosingRenderer
{
    /// <summary>The shift report as a PDF (A4).</summary>
    byte[] Render(CashClosingModel closing);
}

/// <summary>Shift reports with QuestPDF. The Spanish text lives in CashClosingText.resx.</summary>
public sealed class CashClosingRenderer : ICashClosingRenderer
{
    private static readonly ResourceManager Text = new("Dentology.Infrastructure.Pdf.CashClosingText", typeof(CashClosingRenderer).Assembly);
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("es-DO");

    static CashClosingRenderer() => QuestPDF.Settings.License = LicenseType.Community;

    public byte[] Render(CashClosingModel closing)
    {
        ArgumentNullException.ThrowIfNull(closing);
        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(32);
            page.DefaultTextStyle(style => style.FontSize(10).FontColor("#1f2433"));
            page.Header().Element(header => Header(header, closing));
            page.Content().PaddingVertical(14).Element(content => Content(content, closing));
            page.Footer().AlignCenter().Text(Fill("PrintedAt", When(closing.PrintedAt))).FontSize(8).FontColor("#5f6676");
        })).GeneratePdf();
    }

    private static string Get(string key) => Text.GetString(key, CultureInfo.InvariantCulture) ?? key;

    private static string Fill(string key, params object[] values)
    {
        var text = Get(key);
        for (var i = 0; i < values.Length; i++)
        {
            text = text.Replace("{" + i + "}", Convert.ToString(values[i], Culture), StringComparison.Ordinal);
        }

        return text;
    }

    private static string When(DateTime local) => local.ToString("d MMM yyyy, HH:mm", Culture);

    private static string Money(decimal amount) => ReceiptRenderer.Money(amount);

    private static void Header(IContainer container, CashClosingModel closing) => container.Row(row =>
    {
        row.RelativeItem().Column(column =>
        {
            column.Item().Text(closing.ClinicName).Bold().FontSize(14);
            column.Item().Text($"{Get("Branch")}: {closing.BranchName}").FontSize(9).FontColor("#5f6676");
        });
        row.ConstantItem(220).AlignRight().Column(column =>
        {
            column.Item().AlignRight().Text(Get(closing.ClosedAt is null ? "TitleOpen" : "Title")).Bold().FontSize(13).FontColor("#4338ca");
            column.Item().AlignRight().Text($"{Get("Cashier")}: {closing.Cashier}").SemiBold();
        });
    });

    private static void Content(IContainer container, CashClosingModel closing) => container.Column(column =>
    {
        column.Spacing(12);
        column.Item().Background("#f5f6fa").Padding(8).Column(times =>
        {
            times.Item().Text($"{Get("Opened")}: {When(closing.OpenedAt)}");
            if (closing.ClosedAt is { } closedAt)
            {
                times.Item().Text($"{Get("Closed")}: {When(closedAt)}" + (closing.ClosedBy is { } by ? $" · {Get("ClosedBy")}: {by}" : string.Empty));
            }
        });

        column.Item().Text(Get("ByMethod")).Bold();
        column.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn();
                columns.ConstantColumn(70);
                columns.ConstantColumn(110);
            });
            HeaderCells(table, Get("Method"), Get("Count"), Get("Amount"));
            foreach (var method in closing.ByMethod)
            {
                Cell(table).Text(Get("Method_" + method.Method));
                Cell(table).AlignRight().Text(method.Count.ToString(Culture));
                Cell(table).AlignRight().Text(Money(method.Amount));
            }

            table.Cell().PaddingTop(4).Text(Get("TotalCollected")).Bold();
            table.Cell().PaddingTop(4).AlignRight().Text(closing.ByMethod.Sum(m => m.Count).ToString(Culture)).Bold();
            table.Cell().PaddingTop(4).AlignRight().Text(Money(closing.TotalCollected)).Bold();
        });

        column.Item().Border(1).BorderColor("#d5d8e1").Padding(8).Column(cash =>
        {
            Line(cash, Get("OpeningFloat"), Money(closing.OpeningFloat));
            Line(cash, Get("CashPayments"), Money(closing.CashPayments));
            Line(cash, Get("ExpectedCash"), Money(closing.ExpectedCash), bold: true);
            if (closing.CountedCash is { } counted)
            {
                Line(cash, Get("CountedCash"), Money(counted), bold: true);
                Line(cash, Get("Difference"), Money(closing.Difference ?? 0m), bold: true);
            }

            if (closing.Notes is { } notes)
            {
                cash.Item().PaddingTop(4).Text($"{Get("Notes")}: {notes}").FontSize(9);
            }
        });

        var valid = closing.Payments.Where(p => !p.IsVoided).ToList();
        column.Item().Text(Get("Payments")).Bold();
        if (valid.Count == 0)
        {
            column.Item().Text(Get("NoPayments")).FontColor("#5f6676");
        }
        else
        {
            column.Item().Element(table => PaymentsTable(table, valid, withReason: false));
        }

        var voided = closing.Payments.Where(p => p.IsVoided).ToList();
        column.Item().Text(Get("Voided")).Bold();
        if (voided.Count == 0)
        {
            column.Item().Text(Get("NoVoided")).FontColor("#5f6676");
        }
        else
        {
            column.Item().Element(table => PaymentsTable(table, voided, withReason: true));
        }

        column.Item().Text(Get("Invoices")).Bold();
        if (closing.Invoices.Count == 0)
        {
            column.Item().Text(Get("NoInvoices")).FontColor("#5f6676");
        }
        else
        {
            column.Item().Text(Fill("InvoiceRange", closing.Invoices.Min(i => i.Ncf)!, closing.Invoices.Max(i => i.Ncf)!)).FontSize(9).FontColor("#5f6676");
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.ConstantColumn(95);
                    columns.ConstantColumn(50);
                    columns.RelativeColumn();
                    columns.ConstantColumn(100);
                });
                HeaderCells(table, Get("Ncf"), Get("Time"), Get("Customer"), Get("Total"));
                foreach (var invoice in closing.Invoices)
                {
                    Cell(table).Text(invoice.Ncf);
                    Cell(table).Text(invoice.IssuedAt.ToString("HH:mm", Culture));
                    Cell(table).Text(invoice.IsVoided ? $"{invoice.CustomerName} · {Get("VoidedTag")}" : invoice.CustomerName);
                    Cell(table).AlignRight().Text(Money(invoice.Total));
                }
            });
        }

        column.Item().PaddingTop(30).Row(row =>
        {
            row.RelativeItem().BorderTop(1).BorderColor("#1f2433").PaddingTop(4).AlignCenter().Text(Get("Signature")).FontSize(9);
            row.ConstantItem(40);
            row.RelativeItem().BorderTop(1).BorderColor("#1f2433").PaddingTop(4).AlignCenter().Text(Get("SignatureSupervisor")).FontSize(9);
        });
    });

    private static void PaymentsTable(IContainer container, IReadOnlyList<CashClosingPayment> payments, bool withReason) => container.Table(table =>
    {
        table.ColumnsDefinition(columns =>
        {
            columns.ConstantColumn(70);
            columns.ConstantColumn(45);
            columns.RelativeColumn();
            columns.ConstantColumn(80);
            columns.ConstantColumn(90);
        });
        HeaderCells(table, Get("Receipt"), Get("Time"), withReason ? $"{Get("Patient")} · {Get("VoidReason")}" : Get("Patient"), Get("Method"), Get("Amount"));
        foreach (var payment in payments)
        {
            Cell(table).Text(payment.Number);
            Cell(table).Text(payment.PaidAt.ToString("HH:mm", Culture));
            Cell(table).Text(withReason ? $"{payment.PatientName} · {payment.VoidReason}" : payment.PatientName);
            Cell(table).Text(Get("Method_" + payment.Method));
            Cell(table).AlignRight().Text(Money(payment.Amount));
        }
    });

    private static void HeaderCells(TableDescriptor table, params string[] titles)
    {
        for (var i = 0; i < titles.Length; i++)
        {
            var cell = table.Cell().BorderBottom(1).BorderColor("#d5d8e1").PaddingBottom(4);
            if (i > 0 && i == titles.Length - 1)
            {
                cell = cell.AlignRight();
            }

            cell.Text(titles[i]).SemiBold();
        }
    }

    private static IContainer Cell(TableDescriptor table) => table.Cell().BorderBottom(1).BorderColor("#eceef3").PaddingVertical(3);

    private static void Line(ColumnDescriptor column, string label, string value, bool bold = false) => column.Item().Row(row =>
    {
        var name = row.RelativeItem().Text(label);
        var amount = row.ConstantItem(120).AlignRight().Text(value);
        if (bold)
        {
            name.Bold();
            amount.Bold();
        }
    });
}
