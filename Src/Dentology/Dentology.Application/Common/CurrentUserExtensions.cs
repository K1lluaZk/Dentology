using Dentology.Domain.Core;

namespace Dentology.Application.Common;

internal static class CurrentUserExtensions
{
    /// <summary>The signed-in user's id. Endpoints that call this require authentication.</summary>
    public static Guid RequireUserId(this ICurrentUserContext currentUser)
        => currentUser.UserId ?? throw new InvalidOperationException("No signed-in user.");

    public static Guid RequireClinicId(this ICurrentUserContext currentUser)
        => currentUser.ClinicId ?? throw new InvalidOperationException("No current clinic.");
}
