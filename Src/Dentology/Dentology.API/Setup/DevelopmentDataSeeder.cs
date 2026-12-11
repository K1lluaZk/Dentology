using Dentology.Application.Users;
using Dentology.Domain.Identity;
using Dentology.Domain.Patients;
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
    public const string DemoClinicName = "Clínica Dental Demo";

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
            await SeedPatientsAsync(context, services.GetRequiredService<TimeProvider>(), logger);
            await SeedMedicalRecordsAsync(context, logger);
            return;
        }

        var hasher = services.GetRequiredService<IPasswordHasher>();
        var clinic = new Clinic(DemoClinicName);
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
        await SeedPatientsAsync(context, services.GetRequiredService<TimeProvider>(), logger);
        await SeedMedicalRecordsAsync(context, logger);
    }

    /// <summary>Anamnesis and medical alerts for some demo patients, once per demo clinic.</summary>
    private static async Task SeedMedicalRecordsAsync(DentologyDbContext context, ILogger logger)
    {
        var clinic = await context.Clinics.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.Name == DemoClinicName);
        if (clinic is null
            || await context.MedicalAlerts.IgnoreQueryFilters().AnyAsync(a => a.ClinicId == clinic.Id)
            || await context.MedicalHistories.IgnoreQueryFilters().AnyAsync(h => h.ClinicId == clinic.Id))
        {
            return;
        }

        var patients = await context.Patients.IgnoreQueryFilters()
            .Where(p => p.ClinicId == clinic.Id)
            .ToDictionaryAsync(p => p.RecordNumber);
        var count = 0;
        foreach (var demo in DemoMedicalRecords)
        {
            if (!patients.TryGetValue(demo.RecordNumber, out var patient))
            {
                continue;
            }

            var history = MedicalHistory.Next(patient.Id, null, demo.History)!;
            history.ClinicId = clinic.Id;
            context.Add(history);
            foreach (var (description, severity) in demo.Alerts)
            {
                context.Add(new MedicalAlert(patient.Id, description, severity) { ClinicId = clinic.Id });
            }

            count++;
        }

        await context.SaveChangesAsync();
        LogMedicalRecordsSeeded(logger, count);
    }

    /// <summary>Demo insurers (placeholder names) and the patients of the design canvas, once per demo clinic.</summary>
    private static async Task SeedPatientsAsync(DentologyDbContext context, TimeProvider timeProvider, ILogger logger)
    {
        var clinic = await context.Clinics.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.Name == DemoClinicName);
        if (clinic is null
            || await context.Patients.IgnoreQueryFilters().AnyAsync(p => p.ClinicId == clinic.Id)
            || await context.InsuranceProviders.IgnoreQueryFilters().AnyAsync(p => p.ClinicId == clinic.Id))
        {
            return;
        }

        var providers = new[] { new InsuranceProvider("ARS Demo Salud"), new InsuranceProvider("ARS Demo Plus") };
        foreach (var provider in providers)
        {
            provider.ClinicId = clinic.Id;
        }

        context.AddRange(providers);

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(now);
        var number = 1;
        foreach (var demo in DemoPatients)
        {
            var patient = new Patient(number++, demo.FirstName, demo.LastName) { ClinicId = clinic.Id };
            patient.SetDetails(demo.NationalId, demo.BirthDate, demo.Sex, demo.Phone, null, null, null, today);
            patient.ChangeInsurance(demo.Provider is { } index ? providers[index].Id : null, demo.Provider is null ? null : $"POL-{number:00000}", now);
            context.Add(patient);
        }

        await context.SaveChangesAsync();
        LogPatientsSeeded(logger, DemoPatients.Count);
    }

    private sealed record DemoPatient(string FirstName, string LastName, string NationalId, string Phone, DateOnly BirthDate, Sex Sex, int? Provider);

    private static readonly IReadOnlyList<DemoPatient> DemoPatients =
    [
        new("Camila", "Vargas", "40223456781", "8095550118", new DateOnly(1992, 3, 14), Sex.Female, 0),
        new("Mariana", "Santos", "00112345672", "8295550173", new DateOnly(1988, 7, 2), Sex.Female, null),
        new("Luis", "Ramírez", "00176543210", "8095550190", new DateOnly(1975, 11, 23), Sex.Male, 1),
        new("Daniela", "Ortiz", "40211223345", "8495550127", new DateOnly(2001, 1, 9), Sex.Female, null),
        new("Ana", "López", "00155667789", "8095550145", new DateOnly(1969, 5, 30), Sex.Female, 0),
        new("Raúl", "Peralta", "00199887763", "8295550162", new DateOnly(1983, 9, 17), Sex.Male, null),
        new("Lucía", "Rosario", "40244556678", "8095550109", new DateOnly(1996, 12, 4), Sex.Female, null),
        new("José", "Batista", "00133445567", "8495550134", new DateOnly(1958, 4, 21), Sex.Male, 1),
    ];

    private sealed record DemoMedicalRecord(
        int RecordNumber,
        MedicalHistoryContent History,
        IReadOnlyList<(string Description, AlertSeverity Severity)> Alerts);

    private static readonly IReadOnlyList<DemoMedicalRecord> DemoMedicalRecords =
    [
        new(1,
            new("Ninguna conocida", "Warfarina 5 mg diaria", "Penicilina (urticaria)", "Apendicectomía (2015)", false,
                "Bruxismo nocturno", "Prefiere citas temprano en la mañana."),
            [("Alergia a la penicilina", AlertSeverity.Severe), ("Anticoagulantes (warfarina): riesgo de sangrado", AlertSeverity.Caution)]),
        new(3,
            new("Hipertensión controlada", "Losartán 50 mg", "Látex", null, null, "Fumador (10 al día)", null),
            [("Alergia al látex", AlertSeverity.Severe), ("Hipertensión: tomar la presión antes de anestesiar", AlertSeverity.Caution)]),
        new(8,
            new("Diabetes tipo 2", "Metformina 850 mg", null, "Bypass coronario (2019)", null, null, "Consultar con su cardiólogo antes de extracciones."),
            [("Cardiopatía: profilaxis antibiótica según su cardiólogo", AlertSeverity.Caution)]),
        new(2,
            new(null, null, null, null, false, null, null),
            []),
    ];

    [LoggerMessage(Level = LogLevel.Warning, Message =
        "No demo data: set {Key} with `dotnet user-secrets set \"{Key}\" \"<password>\" --project Src/Dentology/Dentology.API` and restart.")]
    private static partial void LogSkipped(ILogger logger, string key);

    [LoggerMessage(Level = LogLevel.Warning, Message =
        "No demo data: {Key} needs at least {MinimumLength} characters with letters and digits.")]
    private static partial void LogWeakPassword(ILogger logger, string key, int minimumLength);

    [LoggerMessage(Level = LogLevel.Information, Message = "Demo clinic created with {Count} users (see README).")]
    private static partial void LogSeeded(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Demo clinic: {Count} patients and 2 insurers created.")]
    private static partial void LogPatientsSeeded(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Demo clinic: anamnesis and medical alerts for {Count} patients.")]
    private static partial void LogMedicalRecordsSeeded(ILogger logger, int count);
}
