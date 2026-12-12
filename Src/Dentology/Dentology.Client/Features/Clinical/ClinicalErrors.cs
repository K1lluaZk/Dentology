using Dentology.Client.Features.Schedule;
using Dentology.Client.Shared.Api;
using Microsoft.Extensions.Localization;

namespace Dentology.Client.Features.Clinical;

/// <summary>Spanish text for a clinical-note or catalog error; other codes (e.g. not_your_appointment) read as scheduling errors.</summary>
public static class ClinicalErrors
{
    public static string Text(IStringLocalizer localizer, ApiError error)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(error);
        if (error.Code is { } code)
        {
            var text = localizer["ClinicalError_" + code];
            if (!text.ResourceNotFound)
            {
                return text;
            }
        }

        return SchedulingErrors.Text(localizer, error);
    }
}
