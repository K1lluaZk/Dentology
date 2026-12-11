using System.Net;
using System.Net.Http.Json;
using Dentology.Contracts.Dtos.Branches;
using Dentology.Contracts.Dtos.Clinics;
using Dentology.Contracts.Dtos.Users;
using Dentology.Domain.Auditing;
using Dentology.Domain.Identity;
using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.API.IntegrationTests;

/// <summary>Settings endpoints are Admin only (work plan §12); every endpoint needs a signed-in user.</summary>
public sealed class PermissionTests : IAsyncLifetime, IDisposable
{
    private readonly DentologyApiFactory _factory = new();

    public async Task InitializeAsync() => await TestData.SeedAsync(_factory);

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _factory.Dispose();

    [Theory]
    [InlineData("/api/branches")]
    [InlineData("/api/users")]
    [InlineData("/api/clinic")]
    [InlineData("/api/auth/me")]
    public async Task Anonymous_Is401(string url)
    {
        using var client = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(url)).StatusCode);
    }

    [Theory]
    [InlineData(UserRole.Dentist)]
    [InlineData(UserRole.Receptionist)]
    [InlineData(UserRole.Assistant)]
    public async Task NonAdmin_CannotChangeSettings_Is403(UserRole role)
    {
        using var client = await TestData.SignedInClientAsync(_factory, role);

        var createBranch = await client.PostAsJsonAsync("/api/branches", new SaveBranchRequest { Name = "Nueva" });
        var listUsers = await client.GetAsync("/api/users");
        var createUser = await client.PostAsJsonAsync("/api/users", new CreateUserRequest
        {
            Email = "x@clinica-a.do",
            FullName = "X",
            Role = "Admin",
            Password = "Clave1234",
        });
        var updateClinic = await client.PutAsJsonAsync("/api/clinic", new UpdateClinicRequest { Name = "Otra" });

        Assert.Equal(HttpStatusCode.Forbidden, createBranch.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, listUsers.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, createUser.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, updateClinic.StatusCode);
    }

    [Fact]
    public async Task NonAdmin_CanReadBranchesAndClinic()
    {
        using var client = await TestData.SignedInClientAsync(_factory, UserRole.Assistant);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/branches")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/clinic")).StatusCode);
    }

    [Fact]
    public async Task Admin_CreatesABranch_AndTheChangeIsAudited()
    {
        using var admin = await TestData.SignedInClientAsync(_factory, UserRole.Admin);

        var response = await admin.PostAsJsonAsync("/api/branches", new SaveBranchRequest { Name = "Sede Norte" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var branch = await response.Content.ReadFromJsonAsync<BranchDto>();
        Assert.Equal("America/Santo_Domingo", branch!.TimeZoneId);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<DentologyDbContext>();
        var log = await context.AuditLogs.IgnoreQueryFilters().SingleAsync(l => l.EntityId == branch.Id);
        Assert.Equal(AuditAction.Created, log.Action);
        Assert.NotNull(log.UserId);
    }

    [Fact]
    public async Task Admin_CreatesAUser_WhoCanSignIn_AndThePasswordIsNotAudited()
    {
        using var admin = await TestData.SignedInClientAsync(_factory, UserRole.Admin);

        var response = await admin.PostAsJsonAsync("/api/users", new CreateUserRequest
        {
            Email = "nueva@clinica-a.do",
            FullName = "Dra. Nueva",
            Role = "Dentist",
            Password = "Clave1234",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var login = await _factory.CreateClient().PostAsJsonAsync(
            "/api/auth/login",
            new Contracts.Dtos.Auth.LoginRequest { Email = "nueva@clinica-a.do", Password = "Clave1234" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var user = await response.Content.ReadFromJsonAsync<UserDto>();
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<DentologyDbContext>();
        var log = await context.AuditLogs.IgnoreQueryFilters().SingleAsync(l => l.EntityId == user!.Id);
        Assert.DoesNotContain("PasswordHash", log.Changes, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Admin_CannotReuseAnEmailFromAnotherClinic()
    {
        using var admin = await TestData.SignedInClientAsync(_factory, UserRole.Admin);

        var response = await admin.PostAsJsonAsync("/api/users", new CreateUserRequest
        {
            Email = TestData.Email(UserRole.Dentist, "b"),
            FullName = "Duplicado",
            Role = "Dentist",
            Password = "Clave1234",
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }
}
