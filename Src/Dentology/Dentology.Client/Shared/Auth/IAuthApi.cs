using Dentology.Contracts.Dtos.Auth;

namespace Dentology.Client.Shared.Auth;

/// <summary>The API's /api/auth endpoints. The browser keeps the refresh cookie; this code never sees it.</summary>
public interface IAuthApi
{
    /// <summary>Signs in. Returns the session, or the reason it failed.</summary>
    Task<(SessionResponse? Session, SignInResult Result)> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    /// <summary>New session from the refresh cookie, or null when there is no valid cookie.</summary>
    Task<SessionResponse?> RefreshAsync(CancellationToken cancellationToken = default);

    Task LogoutAsync(CancellationToken cancellationToken = default);
}
