using System.Net;
using Dentology.Client.Shared.Api;
using Microsoft.Extensions.Localization;

namespace Dentology.Client.Features.Schedule;

/// <summary>Spanish text for a scheduling error: one message per API code, then a generic one.</summary>
public static class SchedulingErrors
{
    public static string Text(IStringLocalizer localizer, ApiError error)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(error);
        if (error.IsNetwork)
        {
            return localizer["Common_NetworkError"];
        }

        if (error.Code is { } code)
        {
            var text = localizer["SchedulingError_" + code];
            if (!text.ResourceNotFound)
            {
                return text;
            }
        }

        return error.Status switch
        {
            HttpStatusCode.Forbidden => localizer["Common_Forbidden"],
            HttpStatusCode.NotFound => localizer["SchedulingError_not_found"],
            _ => localizer["Common_SaveError"],
        };
    }
}
