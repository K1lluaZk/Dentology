using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;

namespace Dentology.Client.Shared.Auth;

/// <summary>
/// Exposes the signed-in user to the Blazor auth system.
/// Phase 0 stub: always anonymous. Sprint 1 reads the in-memory JWT access token
/// and refreshes it through the httpOnly refresh-token cookie.
/// </summary>
public sealed class JwtAuthenticationStateProvider : AuthenticationStateProvider
{
    private static readonly AuthenticationState Anonymous = new(new ClaimsPrincipal(new ClaimsIdentity()));

    public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(Anonymous);
}
