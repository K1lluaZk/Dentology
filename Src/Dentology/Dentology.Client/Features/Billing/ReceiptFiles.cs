using Dentology.Client.Shared.Api;
using Dentology.Contracts.Dtos.Billing;
using Microsoft.JSInterop;

namespace Dentology.Client.Features.Billing;

/// <summary>Downloads a payment's PDF receipt through the browser (dentology.saveFile in index.html).</summary>
public static class ReceiptFiles
{
    public const string SaveFunction = "dentology.saveFile";

    public static string FileName(PaymentDto payment)
    {
        ArgumentNullException.ThrowIfNull(payment);
        return $"recibo-{payment.Number}.pdf";
    }

    /// <summary>The API error, or null once the file was handed to the browser.</summary>
    public static async Task<ApiError?> DownloadAsync(IBillingApi api, IJSRuntime js, PaymentDto payment)
    {
        ArgumentNullException.ThrowIfNull(api);
        ArgumentNullException.ThrowIfNull(js);
        ArgumentNullException.ThrowIfNull(payment);
        var result = await api.GetReceiptAsync(payment.Id);
        if (result.Error is { } error)
        {
            return error;
        }

        await js.InvokeVoidAsync(SaveFunction, FileName(payment), "application/pdf", result.Value);
        return null;
    }
}
