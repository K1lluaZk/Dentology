using Dentology.Contracts.Dtos.Auth;

namespace Dentology.Client.Shared.Auth;

/// <summary>Sign in and out from components. Implemented by <see cref="JwtAuthenticationStateProvider"/>.</summary>
public interface ISessionService
{
    Task<SignInResult> SignInAsync(LoginRequest request, CancellationToken cancellationToken = default);

    Task SignOutAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// The access token for API calls, refreshed through the cookie when it is about to expire.
    /// Null when signed out.
    /// </summary>
    Task<string?> GetAccessTokenAsync(CancellationToken cancellationToken = default);
}
