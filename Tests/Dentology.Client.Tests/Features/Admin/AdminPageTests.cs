using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Bunit;
using Dentology.Client.Features.Admin;
using Dentology.Client.Shared.Api;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Branches;
using Dentology.Contracts.Dtos.Users;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Features.Admin;

public class AdminPageTests : SpanishTestContext
{
    private static readonly Guid Me = Guid.NewGuid();
    private readonly FakeUsersApi _api = new();

    public AdminPageTests()
    {
        Services.AddSingleton<IUsersApi>(_api);
        AddAuthorization().SetAuthorized("Ana Admin").SetRoles(Roles.Admin).SetClaims(new Claim("sub", Me.ToString()));
        _api.Users.Add(new UserDto(Me, "ana@clinica.do", "Ana Admin", Roles.Admin, null, true));
        _api.Users.Add(new UserDto(Guid.NewGuid(), "dra@clinica.do", "Dra. Pérez", Roles.Dentist, _api.Branch.Id, true));
        _api.Users.Add(new UserDto(Guid.NewGuid(), "rosa@clinica.do", "Rosa Recepción", Roles.Receptionist, null, true) { IsLockedOut = true });
        _api.Users.Add(new UserDto(Guid.NewGuid(), "viejo@clinica.do", "Ex Asistente", Roles.Assistant, null, false));
    }

    [Fact]
    public void Users_ShowRoleBranchAndState_InactiveHiddenByDefault()
    {
        var cut = Render<AdminPage>();

        var rows = cut.FindAll(".users-table tbody tr");
        Assert.Equal(3, rows.Count);
        var dentist = cut.Find("tr[data-user='dra@clinica.do']");
        Assert.Contains("Dentista", dentist.QuerySelector(".role-badge")!.TextContent, StringComparison.Ordinal);
        Assert.Contains("Sede Central", dentist.TextContent, StringComparison.Ordinal);
        Assert.Contains("Bloqueado", cut.Find("tr[data-user='rosa@clinica.do'] .state").TextContent, StringComparison.Ordinal);
        Assert.Contains("Tú", cut.Find("tr[data-user='ana@clinica.do']").TextContent, StringComparison.Ordinal);

        cut.Find(".show-inactive").Change(true);

        Assert.Contains("Inactivo", cut.Find("tr[data-user='viejo@clinica.do'] .state").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void RoleCards_CountActiveUsers_AndFilterTheList()
    {
        var cut = Render<AdminPage>();

        Assert.Equal("0", cut.Find(".role-card[data-role='Assistant'] .role-count").TextContent);
        cut.Find(".role-card[data-role='Dentist']").Click();

        var row = Assert.Single(cut.FindAll(".users-table tbody tr"));
        Assert.Contains("Dra. Pérez", row.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Search_MatchesNameOrEmail()
    {
        var cut = Render<AdminPage>();

        cut.Find(".user-search").Input("rosa@");

        Assert.Contains("Rosa Recepción", Assert.Single(cut.FindAll(".users-table tbody tr")).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void CreatingAUser_SendsItAndListsIt()
    {
        var cut = Render<AdminPage>();
        cut.Find(".new-user").Click();
        cut.Find(".user-email").Change("nuevo@clinica.do");
        cut.Find(".user-name").Change("Dr. Nuevo");
        cut.Find(".user-role").Change(Roles.Dentist);
        cut.Find(".user-branch").Change(_api.Branch.Id.ToString());
        cut.Find(".user-password").Change("Clave1234");

        cut.Find(".user-form form").Submit();

        var created = Assert.Single(_api.Created);
        Assert.Equal(("nuevo@clinica.do", "Dr. Nuevo", Roles.Dentist, (Guid?)_api.Branch.Id), (created.Email, created.FullName, created.Role, created.BranchId));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("tr[data-user='nuevo@clinica.do']")));
        Assert.Contains("Se creó la cuenta de Dr. Nuevo", cut.Find(".admin-message").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void AWeakPassword_IsStoppedHere()
    {
        var cut = Render<AdminPage>();
        cut.Find(".new-user").Click();
        cut.Find(".user-email").Change("nuevo@clinica.do");
        cut.Find(".user-name").Change("Dr. Nuevo");
        cut.Find(".user-password").Change("corta");

        cut.Find(".user-form form").Submit();

        Assert.Empty(_api.Created);
        Assert.Contains("al menos 8 caracteres", cut.Find(".user-form .alert-error").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void ATakenEmail_IsExplained()
    {
        _api.Error = new ApiError(HttpStatusCode.Conflict, "email_taken", new Dictionary<string, JsonElement>());
        var cut = Render<AdminPage>();
        cut.Find(".new-user").Click();
        cut.Find(".user-email").Change("dra@clinica.do");
        cut.Find(".user-name").Change("Otra");
        cut.Find(".user-password").Change("Clave1234");

        cut.Find(".user-form form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("Ya existe un usuario con ese correo", cut.Find(".user-form .alert-error").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void EditingAUser_ChangesRoleAndDeactivates()
    {
        var cut = Render<AdminPage>();
        cut.Find("tr[data-user='dra@clinica.do'] .edit").Click();
        cut.Find(".user-role").Change(Roles.Assistant);
        cut.Find(".user-active").Change(false);

        cut.Find(".user-form form").Submit();

        var (id, request) = Assert.Single(_api.Updated);
        Assert.Equal(_api.Users.Single(u => u.Email == "dra@clinica.do").Id, id);
        Assert.Equal((Roles.Assistant, false, (Guid?)_api.Branch.Id), (request.Role, request.IsActive, request.BranchId));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("tr[data-user='dra@clinica.do']")));
    }

    [Fact]
    public void TheAdmin_CannotChangeTheirOwnRoleOrDeactivateThemselves()
    {
        var cut = Render<AdminPage>();

        cut.Find("tr[data-user='ana@clinica.do'] .edit").Click();

        Assert.True(cut.Find(".user-role").HasAttribute("disabled"));
        Assert.True(cut.Find(".user-active").HasAttribute("disabled"));
        Assert.Contains("No puedes cambiar tu propio rol", cut.Find(".user-form").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void ResettingAPassword_UnlocksTheAccount()
    {
        var cut = Render<AdminPage>();
        cut.Find("tr[data-user='rosa@clinica.do'] .reset").Click();
        cut.Find(".new-password").Change("Nueva1234");
        cut.Find(".confirm-password").Change("Nueva1234");

        cut.Find(".password-form form").Submit();

        Assert.Equal("Nueva1234", Assert.Single(_api.Resets).Request.NewPassword);
        cut.WaitForAssertion(() => Assert.Contains("Activo", cut.Find("tr[data-user='rosa@clinica.do'] .state").TextContent, StringComparison.Ordinal));
        Assert.Contains("Contraseña de Rosa Recepción actualizada", cut.Find(".admin-message").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void MismatchedPasswords_AreStoppedHere()
    {
        var cut = Render<AdminPage>();
        cut.Find("tr[data-user='rosa@clinica.do'] .reset").Click();
        cut.Find(".new-password").Change("Nueva1234");
        cut.Find(".confirm-password").Change("Nueva12345");

        cut.Find(".password-form form").Submit();

        Assert.Empty(_api.Resets);
        Assert.Contains("no coinciden", cut.Find(".password-form .alert-error").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void RolesTab_ShowsTheMatrix_WithTheAdminHoldingEverything()
    {
        var cut = Render<AdminPage>();

        cut.Find(".roles-tab").Click();

        Assert.Equal(Permissions.All.Count, cut.FindAll(".permission-matrix tbody tr").Count);
        Assert.Equal(Permissions.All.Count, cut.FindAll(".permission-matrix td.granted[data-role='Admin']").Count);
        var voids = cut.Find("tr[data-permission='payments.void']");
        Assert.Contains("Anular pagos y facturas", voids.TextContent, StringComparison.Ordinal);
        Assert.NotNull(voids.QuerySelector("td.denied[data-role='Receptionist']"));
    }

    [Fact]
    public void EveryPermission_HasASpanishName()
    {
        var resx = System.Xml.Linq.XDocument.Load(Path.Combine(AppContext.BaseDirectory, "SharedResource.es.resx"));
        var keys = resx.Root!.Elements("data").Select(e => (string)e.Attribute("name")!).ToHashSet();

        Assert.All(Permissions.All, p => Assert.Contains(AdminErrors.PermissionKey(p), keys));
        Assert.All(Roles.All, r => Assert.Contains($"Admin_RolePlural_{r}", keys));
    }
}

internal sealed class FakeUsersApi : IUsersApi
{
    public BranchDto Branch { get; } = new(Guid.NewGuid(), "Sede Central", null, null, "America/Santo_Domingo");

    public List<UserDto> Users { get; } = [];

    public List<CreateUserRequest> Created { get; } = [];

    public List<(Guid Id, UpdateUserRequest Request)> Updated { get; } = [];

    public List<(Guid Id, ResetPasswordRequest Request)> Resets { get; } = [];

    public ApiError? Error { get; set; }

    public Task<ApiResult<List<UserDto>>> GetAllAsync(CancellationToken cancellationToken = default) => Ok(Users.ToList());

    public Task<ApiResult<List<BranchDto>>> GetBranchesAsync(CancellationToken cancellationToken = default) => Ok(new List<BranchDto> { Branch });

    public Task<ApiResult<UserDto>> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken = default)
    {
        if (TakeError() is { } error)
        {
            return Task.FromResult(ApiResult.Fail<UserDto>(error));
        }

        Created.Add(request);
        var user = new UserDto(Guid.NewGuid(), request.Email, request.FullName, request.Role, request.BranchId, true);
        Users.Add(user);
        return Ok(user);
    }

    public Task<ApiResult<UserDto>> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken cancellationToken = default)
    {
        Updated.Add((id, request));
        var index = Users.FindIndex(u => u.Id == id);
        Users[index] = Users[index] with { FullName = request.FullName, Role = request.Role, BranchId = request.BranchId, IsActive = request.IsActive };
        return Ok(Users[index]);
    }

    public Task<ApiResult<UserDto>> ResetPasswordAsync(Guid id, ResetPasswordRequest request, CancellationToken cancellationToken = default)
    {
        Resets.Add((id, request));
        var index = Users.FindIndex(u => u.Id == id);
        Users[index] = Users[index] with { IsLockedOut = false };
        return Ok(Users[index]);
    }

    private ApiError? TakeError()
    {
        var error = Error;
        Error = null;
        return error;
    }

    private static Task<ApiResult<T>> Ok<T>(T value) => Task.FromResult(ApiResult.Ok(value));
}
