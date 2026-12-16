using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dentology.Contracts.Dtos.Auth;
using Dentology.Contracts.Dtos.Users;
using Dentology.Domain.Identity;

namespace Dentology.API.IntegrationTests;

/// <summary>The admin console: password resets: who may, and what a reset ends.</summary>
public sealed class UserAdminEndpointsTests : IAsyncLifetime, IDisposable
{
    private const string NewPassword = "Nueva1234";
    private readonly DentologyApiFactory _factory = new();
    private HttpClient _admin = null!;
    private UserDto _dentist = null!;

    public async Task InitializeAsync()
    {
        await TestData.SeedAsync(_factory);
        _admin = await TestData.SignedInClientAsync(_factory, UserRole.Admin);
        var users = await _admin.GetFromJsonAsync<List<UserDto>>("/api/users");
        _dentist = users!.Single(u => u.Email == TestData.Email(UserRole.Dentist));
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose()
    {
        _admin.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Reset_ChangesThePassword_AndSignsTheUserOutEverywhere()
    {
        using var dentist = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await dentist.PostAsJsonAsync("/api/auth/login", Login(TestData.Password))).StatusCode);

        var reset = await _admin.PostAsJsonAsync($"/api/users/{_dentist.Id}/password", new ResetPasswordRequest { NewPassword = NewPassword });

        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.False((await reset.Content.ReadFromJsonAsync<UserDto>())!.IsLockedOut);
        Assert.Equal(HttpStatusCode.Unauthorized, (await dentist.PostAsync("/api/auth/refresh", null)).StatusCode);
        using var fresh = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await fresh.PostAsJsonAsync("/api/auth/login", Login(TestData.Password))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await fresh.PostAsJsonAsync("/api/auth/login", Login(NewPassword))).StatusCode);
    }

    [Fact]
    public async Task Reset_WithAWeakPassword_Is400()
    {
        var response = await _admin.PostAsJsonAsync($"/api/users/{_dentist.Id}/password", new ResetPasswordRequest { NewPassword = "solotexto" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("weak_password", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Theory]
    [InlineData(UserRole.Dentist)]
    [InlineData(UserRole.Receptionist)]
    [InlineData(UserRole.Assistant)]
    public async Task OnlyTheAdmin_ResetsPasswords(UserRole role)
    {
        using var client = await TestData.SignedInClientAsync(_factory, role);

        var response = await client.PostAsJsonAsync($"/api/users/{_dentist.Id}/password", new ResetPasswordRequest { NewPassword = NewPassword });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AnotherClinicsAdmin_Gets404()
    {
        using var adminB = await TestData.SignedInClientAsync(_factory, UserRole.Admin, "b");

        var response = await adminB.PostAsJsonAsync($"/api/users/{_dentist.Id}/password", new ResetPasswordRequest { NewPassword = NewPassword });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Anonymous_Is401()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync($"/api/users/{_dentist.Id}/password", new ResetPasswordRequest { NewPassword = NewPassword });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private LoginRequest Login(string password) => new() { Email = _dentist.Email, Password = password };
}
