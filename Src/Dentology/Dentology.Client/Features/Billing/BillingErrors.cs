using Dentology.Client.Features.Schedule;
using Dentology.Client.Shared.Api;
using Microsoft.Extensions.Localization;

namespace Dentology.Client.Features.Billing;

/// <summary>Spanish text for a billing error; other codes read as scheduling errors.</summary>
public static class BillingErrors
{
    public static string Text(IStringLocalizer localizer, ApiError error)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(error);
        if (error.Code is { } code)
        {
            var text = localizer["BillingError_" + code];
            if (!text.ResourceNotFound)
            {
                return text;
            }
        }

        return SchedulingErrors.Text(localizer, error);
    }
}
