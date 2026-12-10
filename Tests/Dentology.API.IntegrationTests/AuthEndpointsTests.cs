using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dentology.Contracts.Dtos.Auth;
using Dentology.Domain.Identity;

namespace Dentology.API.IntegrationTests;

public sealed class AuthEndpointsTests : IAsyncLifetime, IDisposable
{
    private readonly DentologyApiFactory _factory = new();
    private TestData _data = null!;

    public async Task InitializeAsync() => _data = await TestData.SeedAsync(_factory);

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Login_ReturnsAccessTokenAndHttpOnlyRefreshCookie()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", Login(UserRole.Receptionist, rememberMe: true));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var session = await response.Content.ReadFromJsonAsync<SessionResponse>();
        Assert.False(string.IsNullOrEmpty(session!.AccessToken));
        Assert.Equal("Receptionist", session.User.Role);
        Assert.Equal(_data.ClinicA.Id, session.User.ClinicId);
        Assert.Equal("Clínica A", session.User.ClinicName);

        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith("dentology_refresh=", cookie, StringComparison.Ordinal);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/auth", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("expires=", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("refreshToken", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Login_WithoutRememberMe_SetsASessionCookie()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", Login(UserRole.Dentist));

        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.DoesNotContain("expires=", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Login_WithWrongPassword_Is401WithCodeAndRemainingAttempts()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest { Email = TestData.Email(UserRole.Dentist), Password = "Equivocada1" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(AuthErrorCodes.InvalidCredentials, problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(4, problem.RootElement.GetProperty("remainingAttempts").GetInt32());
    }

    [Fact]
    public async Task Login_FiveWrongPasswords_LocksTheAccount()
    {
        using var client = _factory.CreateClient();
        var wrong = new LoginRequest { Email = TestData.Email(UserRole.Assistant), Password = "Equivocada1" };
        HttpResponseMessage response = null!;
        for (var i = 0; i < 5; i++)
        {
            response = await client.PostAsJsonAsync("/api/auth/login", wrong);
        }

        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(AuthErrorCodes.LockedOut, problem.RootElement.GetProperty("code").GetString());

        var withRightPassword = await client.PostAsJsonAsync("/api/auth/login", Login(UserRole.Assistant));
        Assert.Equal(HttpStatusCode.Unauthorized, withRightPassword.StatusCode);
    }

    [Fact]
    public async Task Login_WithInvalidBody_Is400()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Email = "no-es-correo", Password = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_WithTheCookie_ReturnsANewSession_AndTheOldCookieStopsWorking()
    {
        using var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", Login(UserRole.Admin));
        var firstCookie = CookieValue(login);

        var refresh = await client.PostAsync("/api/auth/refresh", null);

        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var session = await refresh.Content.ReadFromJsonAsync<SessionResponse>();
        Assert.Equal("Admin", session!.User.Role);
        Assert.NotEqual(firstCookie, CookieValue(refresh));

        using var replay = _factory.CreateClient(new() { HandleCookies = false });
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        request.Headers.Add("Cookie", $"dentology_refresh={firstCookie}");
        Assert.Equal(HttpStatusCode.Unauthorized, (await replay.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Refresh_WithoutCookie_Is401()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsync("/api/auth/refresh", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Logout_RevokesTheRefreshToken()
    {
        using var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/auth/login", Login(UserRole.Admin));

        var logout = await client.PostAsync("/api/auth/logout", null);
        var refresh = await client.PostAsync("/api/auth/refresh", null);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Me_ReturnsTheSignedInUser()
    {
        using var client = await TestData.SignedInClientAsync(_factory, UserRole.Dentist, "b");

        var me = await client.GetFromJsonAsync<CurrentUserDto>("/api/auth/me");

        Assert.Equal(TestData.Email(UserRole.Dentist, "b"), me!.Email);
        Assert.Equal(_data.ClinicB.Id, me.ClinicId);
    }

    [Fact]
    public async Task Me_WithoutToken_Is401()
    {
        using var client = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Me_WithTamperedToken_Is401()
    {
        using var client = await TestData.SignedInClientAsync(_factory, UserRole.Dentist);
        var token = client.DefaultRequestHeaders.Authorization!.Parameter!;
        client.DefaultRequestHeaders.Authorization = new("Bearer", token[..^4] + "AAAA");

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    private static LoginRequest Login(UserRole role, bool rememberMe = false)
        => new() { Email = TestData.Email(role), Password = TestData.Password, RememberMe = rememberMe };

    private static string CookieValue(HttpResponseMessage response)
    {
        var header = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        return header.Split(';')[0]["dentology_refresh=".Length..];
    }
}
