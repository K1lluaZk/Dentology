using System.Net;
using System.Net.Http.Json;
using Dentology.Contracts.Dtos.Branches;
using Dentology.Contracts.Dtos.Users;
using Dentology.Domain.Identity;

namespace Dentology.API.IntegrationTests;

/// <summary>A user of clinic A never sees or changes clinic B's data: B's rows answer 404.</summary>
public sealed class TenantIsolationTests : IAsyncLifetime, IDisposable
{
    private readonly DentologyApiFactory _factory = new();
    private TestData _data = null!;

    public async Task InitializeAsync() => _data = await TestData.SeedAsync(_factory);

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task BranchList_ShowsOnlyTheOwnClinic()
    {
        using var client = await TestData.SignedInClientAsync(_factory, UserRole.Receptionist);

        var branches = await client.GetFromJsonAsync<List<BranchDto>>("/api/branches");

        var branch = Assert.Single(branches!);
        Assert.Equal(_data.BranchA.Id, branch.Id);
    }

    [Fact]
    public async Task BranchOfAnotherClinic_Is404_ForRead_Update_AndDelete()
    {
        using var admin = await TestData.SignedInClientAsync(_factory, UserRole.Admin);
        var otherBranch = $"/api/branches/{_data.BranchB.Id}";

        var get = await admin.GetAsync(otherBranch);
        var put = await admin.PutAsJsonAsync(otherBranch, new SaveBranchRequest { Name = "Robada" });
        var delete = await admin.DeleteAsync(otherBranch);

        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);

        using var ownerOfB = await TestData.SignedInClientAsync(_factory, UserRole.Admin, "b");
        var stillThere = await ownerOfB.GetFromJsonAsync<BranchDto>(otherBranch);
        Assert.Equal("Sede B", stillThere!.Name);
    }

    [Fact]
    public async Task UserList_ShowsOnlyTheOwnClinic()
    {
        using var admin = await TestData.SignedInClientAsync(_factory, UserRole.Admin);

        var users = await admin.GetFromJsonAsync<List<UserDto>>("/api/users");

        Assert.Equal(4, users!.Count);
        Assert.All(users, u => Assert.EndsWith("@clinica-a.do", u.Email, StringComparison.Ordinal));
    }

    [Fact]
    public async Task UserOfAnotherClinic_CannotBeUpdated()
    {
        using var adminB = await TestData.SignedInClientAsync(_factory, UserRole.Admin, "b");
        var usersB = await adminB.GetFromJsonAsync<List<UserDto>>("/api/users");
        var dentistB = usersB!.Single(u => u.Role == "Dentist");

        using var adminA = await TestData.SignedInClientAsync(_factory, UserRole.Admin);
        var response = await adminA.PutAsJsonAsync(
            $"/api/users/{dentistB.Id}",
            new UpdateUserRequest { FullName = "Cambiado", Role = "Dentist", IsActive = false });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task NewUser_WithBranchOfAnotherClinic_IsRejected()
    {
        using var admin = await TestData.SignedInClientAsync(_factory, UserRole.Admin);

        var response = await admin.PostAsJsonAsync("/api/users", new CreateUserRequest
        {
            Email = "nuevo@clinica-a.do",
            FullName = "Nuevo",
            Role = "Dentist",
            BranchId = _data.BranchB.Id,
            Password = "Clave1234",
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Clinic_ReturnsTheOwnClinic()
    {
        using var client = await TestData.SignedInClientAsync(_factory, UserRole.Dentist, "b");

        var response = await client.GetFromJsonAsync<Contracts.Dtos.Clinics.ClinicDto>("/api/clinic");

        Assert.Equal(_data.ClinicB.Id, response!.Id);
    }
}
