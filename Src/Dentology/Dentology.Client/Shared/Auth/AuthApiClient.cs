using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dentology.Contracts.Dtos.Auth;
using Microsoft.AspNetCore.Components.WebAssembly.Http;

namespace Dentology.Client.Shared.Auth;

/// <summary>
/// Calls /api/auth with <c>credentials: include</c>, so the browser sends and stores the
/// httpOnly refresh cookie of the API origin.
/// </summary>
public sealed class AuthApiClient(HttpClient http) : IAuthApi
{
    public async Task<(SessionResponse? Session, SignInResult Result)> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var message = Post("api/auth/login", JsonContent.Create(request));
            using var response = await http.SendAsync(message, cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                var session = await response.Content.ReadFromJsonAsync<SessionResponse>(cancellationToken);
                return session is null ? (null, new SignInResult(SignInError.Unexpected)) : (session, SignInResult.Success);
            }

            return (null, response.StatusCode == HttpStatusCode.Unauthorized
                ? await ReadSignInErrorAsync(response, cancellationToken)
                : new SignInResult(SignInError.Unexpected));
        }
        catch (HttpRequestException)
        {
            return (null, new SignInResult(SignInError.Network));
        }
    }

    public async Task<SessionResponse?> RefreshAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var message = Post("api/auth/refresh");
            using var response = await http.SendAsync(message, cancellationToken);
            return response.IsSuccessStatusCode
                ? await response.Content.ReadFromJsonAsync<SessionResponse>(cancellationToken)
                : null;
        }
        catch (HttpRequestException)
        {
            // API down: behave as signed out; the login screen reports the network problem.
            return null;
        }
    }

    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var message = Post("api/auth/logout");
            using var response = await http.SendAsync(message, cancellationToken);
        }
        catch (HttpRequestException)
        {
            // Signing out locally still works; the refresh token expires on its own.
        }
    }

    private static HttpRequestMessage Post(string url, HttpContent? content = null)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
        message.SetBrowserRequestCredentials(BrowserRequestCredentials.Include);
        return message;
    }

    private static async Task<SignInResult> ReadSignInErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using var problem = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var root = problem.RootElement;
        var code = root.TryGetProperty("code", out var c) ? c.GetString() : null;

        return code switch
        {
            AuthErrorCodes.LockedOut => new SignInResult(
                SignInError.LockedOut,
                LockedUntil: root.TryGetProperty("lockedUntil", out var until) && until.TryGetDateTime(out var value)
                    ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
                    : null),
            AuthErrorCodes.InvalidCredentials => new SignInResult(
                SignInError.InvalidCredentials,
                RemainingAttempts: root.TryGetProperty("remainingAttempts", out var left) && left.ValueKind == JsonValueKind.Number
                    ? left.GetInt32()
                    : null),
            _ => new SignInResult(SignInError.Unexpected),
        };
    }
}
