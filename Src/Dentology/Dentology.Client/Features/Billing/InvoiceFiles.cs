using Dentology.Client.Shared;
using Dentology.Client.Shared.Api;
using Dentology.Contracts.Dtos.Billing;
using Microsoft.JSInterop;

namespace Dentology.Client.Features.Billing;

/// <summary>Downloads an invoice's or a shift report's PDF through the browser.</summary>
public static class InvoiceFiles
{
    public static string FileName(string ncf) => $"factura-{ncf}.pdf";

    /// <summary>The API error, or null once the file was handed to the browser.</summary>
    public static async Task<ApiError?> DownloadAsync(IBillingApi api, IJSRuntime js, Guid invoiceId, string ncf)
    {
        ArgumentNullException.ThrowIfNull(api);
        var result = await api.GetInvoicePdfAsync(invoiceId);
        if (result.Error is { } error)
        {
            return error;
        }

        await BrowserFiles.SaveAsync(js, FileName(ncf), "application/pdf", result.Value!);
        return null;
    }

    public static async Task<ApiError?> DownloadReportAsync(IBillingApi api, IJSRuntime js, CashSessionDto session)
    {
        ArgumentNullException.ThrowIfNull(api);
        ArgumentNullException.ThrowIfNull(session);
        var result = await api.GetSessionReportAsync(session.Id);
        if (result.Error is { } error)
        {
            return error;
        }

        await BrowserFiles.SaveAsync(js, $"cierre-caja-{session.OpenedAt:yyyy-MM-dd-HHmm}.pdf", "application/pdf", result.Value!);
        return null;
    }
}
