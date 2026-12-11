using Dentology.Domain.Core;
using Dentology.Infrastructure.Security;

namespace Dentology.API.Auth;

/// <summary>Reads the user and tenant from the validated JWT of the current request.</summary>
public sealed class HttpCurrentUserContext(IHttpContextAccessor httpContextAccessor) : ICurrentUserContext
{
    public Guid? UserId => ReadGuid(DentologyClaims.UserId);

    public Guid? ClinicId => ReadGuid(DentologyClaims.ClinicId);

    private Guid? ReadGuid(string claimType)
    {
        var user = httpContextAccessor.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        return Guid.TryParse(user.FindFirst(claimType)?.Value, out var value) ? value : null;
    }
}
