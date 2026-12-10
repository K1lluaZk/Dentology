using System.Net.Http.Headers;
using System.Net.Http.Json;
using Dentology.Contracts.Dtos.Auth;
using Dentology.Domain.Identity;
using Dentology.Infrastructure.Security;
using Dentology.Persistence.Context;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.API.IntegrationTests;

/// <summary>Two clinics with one branch and one user per role each, all with <see cref="Password"/>.</summary>
public sealed class TestData
{
    public const string Password = "Prueba1234";

    private TestData(Clinic clinicA, Branch branchA, Clinic clinicB, Branch branchB)
    {
        ClinicA = clinicA;
        BranchA = branchA;
        ClinicB = clinicB;
        BranchB = branchB;
    }

    public Clinic ClinicA { get; }

    public Branch BranchA { get; }

    public Clinic ClinicB { get; }

    public Branch BranchB { get; }

    /// <summary>Email of the user with <paramref name="role"/> in clinic "a" or "b".</summary>
    public static string Email(UserRole role, string clinic = "a")
        => $"{role.ToString().ToLowerInvariant()}@clinica-{clinic}.do";

    public static async Task<TestData> SeedAsync(DentologyApiFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _ = factory.Server; // starts the host: database created and migrated

        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<DentologyDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

        var data = new TestData(
            new Clinic("Clínica A"),
            new Branch("Sede A"),
            new Clinic("Clínica B"),
            new Branch("Sede B"));
        data.BranchA.ClinicId = data.ClinicA.Id;
        data.BranchB.ClinicId = data.ClinicB.Id;
        context.AddRange(data.ClinicA, data.ClinicB, data.BranchA, data.BranchB);

        foreach (var (clinic, key) in new[] { (data.ClinicA, "a"), (data.ClinicB, "b") })
        {
            foreach (var role in Enum.GetValues<UserRole>())
            {
                var user = new User(Email(role, key), $"{role} {key}", role) { ClinicId = clinic.Id };
                user.SetPasswordHash(hasher.Hash(user, Password));
                context.Add(user);
            }
        }

        await context.SaveChangesAsync();
        return data;
    }

    /// <summary>A client signed in as <paramref name="role"/> of clinic "a" (or "b").</summary>
    public static async Task<HttpClient> SignedInClientAsync(DentologyApiFactory factory, UserRole role, string clinic = "a")
    {
        ArgumentNullException.ThrowIfNull(factory);
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest { Email = Email(role, clinic), Password = Password });
        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<SessionResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
        return client;
    }
}
