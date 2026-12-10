using Dentology.Application.Users;
using Dentology.Domain.Identity;
using Dentology.Infrastructure.Security;
using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Dentology.API.Setup;

/// <summary>
/// Development only: creates a demo clinic with one user per role when the database has no clinic.
/// The password comes from configuration (<c>DevSeed:Password</c>, User Secrets), never from code.
/// </summary>
public static partial class DevelopmentDataSeeder
{
    public const string PasswordKey = "DevSeed:Password";

    public static readonly IReadOnlyList<(string Email, string FullName, UserRole Role)> DemoUsers =
    [
        ("admin@dentology.local", "María Rodríguez", UserRole.Admin),
        ("dentista@dentology.local", "Dr. Carlos Méndez", UserRole.Dentist),
        ("recepcion@dentology.local", "Laura Peña", UserRole.Receptionist),
        ("asistente@dentology.local", "José Castillo", UserRole.Assistant),
    ];

    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var password = configuration[PasswordKey];
        if (string.IsNullOrEmpty(password))
        {
            LogSkipped(logger, PasswordKey);
            return;
        }

        if (!PasswordPolicy.IsValid(password))
        {
            LogWeakPassword(logger, PasswordKey, PasswordPolicy.MinimumLength);
            return;
        }

        var context = services.GetRequiredService<DentologyDbContext>();
        if (await context.Clinics.IgnoreQueryFilters().AnyAsync())
        {
            return;
        }

        var hasher = services.GetRequiredService<IPasswordHasher>();
        var clinic = new Clinic("Clínica Dental Demo");
        var branch = new Branch("Sede principal") { ClinicId = clinic.Id };
        context.AddRange(clinic, branch);

        foreach (var (email, fullName, role) in DemoUsers)
        {
            var user = new User(email, fullName, role, branch.Id) { ClinicId = clinic.Id };
            user.SetPasswordHash(hasher.Hash(user, password));
            context.Add(user);
        }

        await context.SaveChangesAsync();
        LogSeeded(logger, DemoUsers.Count);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message =
        "No demo data: set {Key} with `dotnet user-secrets set \"{Key}\" \"<password>\" --project Src/Dentology/Dentology.API` and restart.")]
    private static partial void LogSkipped(ILogger logger, string key);

    [LoggerMessage(Level = LogLevel.Warning, Message =
        "No demo data: {Key} needs at least {MinimumLength} characters with letters and digits.")]
    private static partial void LogWeakPassword(ILogger logger, string key, int minimumLength);

    [LoggerMessage(Level = LogLevel.Information, Message = "Demo clinic created with {Count} users (see README).")]
    private static partial void LogSeeded(ILogger logger, int count);
}
