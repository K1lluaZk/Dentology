using Dentology.Client.Shared.Auth;
using Microsoft.AspNetCore.Components.Authorization;

namespace Dentology.Client.Tests.Auth;

public class JwtAuthenticationStateProviderTests
{
    private readonly FakeAuthApi _api = new();
    private readonly TestClock _clock = new(FakeAuthApi.Now);

    [Fact]
    public async Task WithoutRefreshCookie_UserIsAnonymous()
    {
        var state = await CreateProvider().GetAuthenticationStateAsync();

        Assert.False(state.User.Identity?.IsAuthenticated);
    }

    [Fact]
    public async Task WithRefreshCookie_SessionIsRestoredOnce()
    {
        _api.RefreshResult = FakeAuthApi.Session(role: "Dentist", name: "Dr. Carlos Méndez");
        var provider = CreateProvider();

        var state = await provider.GetAuthenticationStateAsync();
        await provider.GetAuthenticationStateAsync();

        Assert.True(state.User.Identity?.IsAuthenticated);
        Assert.Equal("Dr. Carlos Méndez", state.User.Identity?.Name);
        Assert.True(state.User.IsInRole("Dentist"));
        Assert.Equal(1, _api.RefreshCalls);
    }

    [Fact]
    public async Task SignIn_Succeeds_AndNotifiesTheNewUser()
    {
        _api.LoginResult = (FakeAuthApi.Session(role: "Admin"), SignInResult.Success);
        var provider = CreateProvider();
        AuthenticationState? notified = null;
        provider.AuthenticationStateChanged += async task => notified = await task;

        var result = await provider.SignInAsync(new() { Email = "a@b.do", Password = "x" });

        Assert.True(result.Succeeded);
        Assert.True(notified!.User.IsInRole("Admin"));
        Assert.True((await provider.GetAuthenticationStateAsync()).User.IsInRole("Admin"));
        Assert.Equal(0, _api.RefreshCalls);
    }

    [Fact]
    public async Task SignIn_Fails_AndStaysAnonymous()
    {
        _api.LoginResult = (null, new SignInResult(SignInError.InvalidCredentials, RemainingAttempts: 2));
        var provider = CreateProvider();

        var result = await provider.SignInAsync(new() { Email = "a@b.do", Password = "x" });

        Assert.Equal(2, result.RemainingAttempts);
        Assert.False((await provider.GetAuthenticationStateAsync()).User.Identity?.IsAuthenticated);
    }

    [Fact]
    public async Task SignOut_CallsTheApi_AndClearsTheUser()
    {
        _api.RefreshResult = FakeAuthApi.Session();
        var provider = CreateProvider();
        await provider.GetAuthenticationStateAsync();

        await provider.SignOutAsync();

        Assert.Equal(1, _api.LogoutCalls);
        Assert.False((await provider.GetAuthenticationStateAsync()).User.Identity?.IsAuthenticated);
        Assert.Null(await provider.GetAccessTokenAsync());
    }

    [Fact]
    public async Task GetAccessToken_ReturnsTheCurrentToken_WhileItIsFresh()
    {
        var session = FakeAuthApi.Session();
        _api.LoginResult = (session, SignInResult.Success);
        var provider = CreateProvider();
        await provider.SignInAsync(new() { Email = "a@b.do", Password = "x" });

        Assert.Equal(session.AccessToken, await provider.GetAccessTokenAsync());
        Assert.Equal(0, _api.RefreshCalls);
    }

    [Fact]
    public async Task GetAccessToken_RefreshesWhenAboutToExpire()
    {
        _api.LoginResult = (FakeAuthApi.Session(), SignInResult.Success);
        var provider = CreateProvider();
        await provider.SignInAsync(new() { Email = "a@b.do", Password = "x" });
        var renewed = FakeAuthApi.Session(expiresAt: FakeAuthApi.Now.AddMinutes(30));
        _api.RefreshResult = renewed;

        _clock.Now = FakeAuthApi.Now.AddMinutes(14).AddSeconds(30);

        Assert.Equal(renewed.AccessToken, await provider.GetAccessTokenAsync());
    }

    private JwtAuthenticationStateProvider CreateProvider() => new(_api, _clock);

    private sealed class TestClock(DateTime now) : TimeProvider
    {
        public DateTime Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => new(Now);
    }
}
