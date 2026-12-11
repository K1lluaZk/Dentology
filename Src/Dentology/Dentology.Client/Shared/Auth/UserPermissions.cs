using System.Security.Claims;
using Dentology.Contracts.Auth;

namespace Dentology.Client.Shared.Auth;

/// <summary>Hides what the user's role cannot do. The API enforces the same rules.</summary>
public static class UserPermissions
{
    public static bool Can(this ClaimsPrincipal user, string permission)
    {
        ArgumentNullException.ThrowIfNull(user);
        return Permissions.RolesByPermission.TryGetValue(permission, out var roles) && roles.Any(user.IsInRole);
    }
}
