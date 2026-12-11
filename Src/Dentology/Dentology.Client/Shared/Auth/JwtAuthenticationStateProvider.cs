using System.Security.Claims;
using Dentology.Contracts.Dtos.Auth;
using Microsoft.AspNetCore.Components.Authorization;

namespace Dentology.Client.Shared.Auth;

/// <summary>
/// Exposes the signed-in user to the Blazor auth system. The access token stays in memory only;
/// on page load the session is restored from the API's httpOnly refresh cookie.
/// </summary>
public sealed class JwtAuthenticationStateProvider(IAuthApi authApi, TimeProvider timeProvider)
    : AuthenticationStateProvider, ISessionService
{
    /// <summary>Refresh the access token when less than this is left.</summary>
    public static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(1);

    private static readonly AuthenticationState Anonymous = new(new ClaimsPrincipal(new ClaimsIdentity()));

    private SessionResponse? _session;
    private Task<SessionResponse?>? _restore;
    private bool _restored;

    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        await EnsureRestoredAsync();
        return ToState(_session);
    }

    /// <summary>
    /// First call after the page loads: try the refresh cookie once. A sign-in or sign-out
    /// that happens meanwhile wins over the restored session.
    /// </summary>
    private async Task EnsureRestoredAsync()
    {
        if (!_restored)
        {
            _restore ??= authApi.RefreshAsync();
            var restored = await _restore;
            if (!_restored)
            {
                _restored = true;
                _session = restored;
            }
        }
    }

    public async Task<SignInResult> SignInAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var (session, result) = await authApi.LoginAsync(request, cancellationToken);
        if (session is not null)
        {
            SetSession(session);
        }

        return result;
    }

    public async Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        await authApi.LogoutAsync(cancellationToken);
        SetSession(null);
    }

    public async Task<string?> GetAccessTokenAsync(CancellationToken cancellationToken = default)
    {
        await EnsureRestoredAsync();
        if (_session is null)
        {
            return null;
        }

        if (_session.AccessTokenExpiresAt - timeProvider.GetUtcNow().UtcDateTime > RefreshMargin)
        {
            return _session.AccessToken;
        }

        SetSession(await authApi.RefreshAsync(cancellationToken));
        return _session?.AccessToken;
    }

    private void SetSession(SessionResponse? session)
    {
        _session = session;
        _restored = true;
        NotifyAuthenticationStateChanged(Task.FromResult(ToState(session)));
    }

    private static AuthenticationState ToState(SessionResponse? session)
    {
        if (session is null)
        {
            return Anonymous;
        }

        var user = session.User;
        var identity = new ClaimsIdentity(
            [
                new Claim("sub", user.Id.ToString()),
                new Claim("name", user.FullName),
                new Claim("email", user.Email),
                new Claim("role", user.Role),
                new Claim("clinic_id", user.ClinicId.ToString()),
                new Claim("clinic_name", user.ClinicName),
            ],
            authenticationType: "jwt",
            nameType: "name",
            roleType: "role");
        return new AuthenticationState(new ClaimsPrincipal(identity));
    }
}
