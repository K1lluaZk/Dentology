using Dentology.Application.Users;
using Dentology.Domain.Clinical;
using Dentology.Domain.Identity;
using Dentology.Domain.Patients;
using Dentology.Domain.Scheduling;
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
            await SeedSchedulingAsync(context, services, password, logger);
            await SeedProceduresAsync(context, logger);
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
        await SeedSchedulingAsync(context, services, password, logger);
        await SeedProceduresAsync(context, logger);
    }

    /// <summary>A starter procedure catalog with placeholder prices, once per demo clinic.</summary>
    private static async Task SeedProceduresAsync(DentologyDbContext context, ILogger logger)
    {
        var clinic = await context.Clinics.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.Name == DemoClinicName);
        if (clinic is null || await context.Procedures.IgnoreQueryFilters().AnyAsync(p => p.ClinicId == clinic.Id))
        {
            return;
        }

        foreach (var (code, name, price, category, unit) in DemoProcedures)
        {
            var procedure = new Procedure(code, name, price, category, unit) { ClinicId = clinic.Id };
            procedure.SetSuggestedFor(DemoSuggestions.Where(s => s.Code == code).Select(s => s.Condition));
            context.Add(procedure);
        }

        await context.SaveChangesAsync();
        LogProceduresSeeded(logger, DemoProcedures.Length);
    }

    /// <summary>
    /// Chairs, a second dentist, weekly hours and appointments today and the next working days, once per
    /// demo clinic (also on a database created before the agenda existed).
    /// </summary>
    private static async Task SeedSchedulingAsync(DentologyDbContext context, IServiceProvider services, string password, ILogger logger)
    {
        var clinic = await context.Clinics.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.Name == DemoClinicName);
        if (clinic is null || await context.Chairs.IgnoreQueryFilters().AnyAsync(c => c.ClinicId == clinic.Id))
        {
            return;
        }

        var branch = await context.Branches.IgnoreQueryFilters().Where(b => b.ClinicId == clinic.Id).OrderBy(b => b.CreatedAt).FirstAsync();
        var users = await context.Users.IgnoreQueryFilters().Where(u => u.ClinicId == clinic.Id).ToListAsync();
        var carlos = users.First(u => u.Role == UserRole.Dentist);
        var ana = users.FirstOrDefault(u => u.NormalizedEmail == User.Normalize(SecondDentist.Email));
        if (ana is null)
        {
            ana = new User(SecondDentist.Email, SecondDentist.FullName, UserRole.Dentist, branch.Id) { ClinicId = clinic.Id };
            ana.SetPasswordHash(services.GetRequiredService<IPasswordHasher>().Hash(ana, password));
            context.Add(ana);
        }

        var chairs = Enumerable.Range(1, 3).Select(n => new Chair(branch.Id, $"Sillón {n:00}", n) { ClinicId = clinic.Id }).ToList();
        context.AddRange(chairs);

        // Monday to Saturday, so the demo agenda works any day but Sunday.
        foreach (var day in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday })
        {
            context.Add(new DentistSchedule(carlos.Id, branch.Id, day, new TimeOnly(8, 0), new TimeOnly(12, 0)) { ClinicId = clinic.Id });
            context.Add(new DentistSchedule(carlos.Id, branch.Id, day, new TimeOnly(14, 0), new TimeOnly(18, 0)) { ClinicId = clinic.Id });
            context.Add(new DentistSchedule(ana.Id, branch.Id, day, new TimeOnly(8, 0), new TimeOnly(14, 0)) { ClinicId = clinic.Id });
        }

        var patients = await context.Patients.IgnoreQueryFilters()
            .Where(p => p.ClinicId == clinic.Id)
            .OrderBy(p => p.RecordNumber)
            .Select(p => p.Id)
            .ToListAsync();
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(branch.TimeZoneId);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime, timeZone));
        var days = Enumerable.Range(0, 7).Select(today.AddDays).Where(d => d.DayOfWeek != DayOfWeek.Sunday).Take(3).ToList();
        DateTime Utc(DateOnly day, int hour, int minute) => TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(new TimeOnly(hour, minute)), timeZone);

        var number = await context.Appointments.IgnoreQueryFilters().Where(a => a.ClinicId == clinic.Id).CountAsync() + 1;
        var count = 0;
        foreach (var (dayIndex, slots) in DemoAppointments.Select((slots, i) => (i, slots)))
        {
            if (dayIndex >= days.Count || patients.Count == 0)
            {
                break;
            }

            foreach (var slot in slots)
            {
                var dentist = slot.Dentist == 0 ? carlos : ana;
                var start = Utc(days[dayIndex], slot.Hour, slot.Minute);
                var appointment = new Appointment(
                    number++,
                    patients[slot.Patient % patients.Count],
                    branch.Id,
                    dentist.Id,
                    chairs[slot.Chair].Id,
                    start,
                    start.AddMinutes(slot.Minutes),
                    slot.Reason)
                { ClinicId = clinic.Id };
                context.Add(appointment);
                var booked = appointment.Booked(DateTime.UtcNow);
                booked.ClinicId = clinic.Id;
                context.Add(booked);
                if (slot.CancelledBecause is { } reason)
                {
                    var cancelled = appointment.Cancel(reason, DateTime.UtcNow);
                    cancelled.ClinicId = clinic.Id;
                    context.Add(cancelled);
                }

                count++;
            }
        }

        context.Add(new BlockedSlot(branch.Id, chairs[2].Id, null, Utc(days[0], 12, 0), Utc(days[0], 13, 0), "Mantenimiento del sillón")
        {
            ClinicId = clinic.Id,
        });

        await context.SaveChangesAsync();
        LogSchedulingSeeded(logger, chairs.Count, count);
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

    private static readonly (string Email, string FullName) SecondDentist = ("dentista2@dentology.local", "Dra. Ana Gómez");

    /// <summary>Dentist 0 = Dr. Carlos Méndez, 1 = Dra. Ana Gómez; Chair is the index of Sillón 01–03; Patient the index of HC-0001…</summary>
    private sealed record DemoAppointment(int Dentist, int Chair, int Patient, int Hour, int Minute, int Minutes, string Reason, string? CancelledBecause = null);

    private static readonly IReadOnlyList<IReadOnlyList<DemoAppointment>> DemoAppointments =
    [
        [
            new(0, 0, 0, 8, 0, 60, "Limpieza y profilaxis"),
            new(0, 0, 1, 9, 30, 90, "Endodoncia pieza 36"),
            new(1, 1, 2, 8, 30, 60, "Evaluación inicial"),
            new(1, 1, 3, 10, 0, 45, "Control de ortodoncia"),
            new(0, 2, 4, 11, 0, 60, "Resina pieza 21", "La paciente pidió otra fecha"),
            new(1, 2, 5, 13, 0, 60, "Extracción pieza 48"),
            new(0, 0, 6, 14, 30, 60, "Corona pieza 46"),
        ],
        [
            new(0, 0, 7, 9, 0, 60, "Limpieza y profilaxis"),
            new(1, 1, 0, 10, 0, 30, "Revisión"),
            new(1, 2, 2, 11, 30, 60, "Blanqueamiento"),
        ],
        [
            new(0, 1, 3, 8, 0, 120, "Cirugía de implante"),
            new(1, 0, 5, 12, 0, 60, "Control post extracción"),
        ],
    ];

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

    /// <summary>Placeholder prices in DOP until the clinic gives its real list (work plan §20).</summary>
    private static readonly (string Code, string Name, decimal Price, ProcedureCategory Category, ChargeUnit Unit)[] DemoProcedures =
    [
        ("CON-01", "Consulta y evaluación", 1500m, ProcedureCategory.Diagnostic, ChargeUnit.General),
        ("RX-01", "Radiografía periapical", 500m, ProcedureCategory.Diagnostic, ChargeUnit.General),
        ("RX-02", "Radiografía panorámica", 1800m, ProcedureCategory.Diagnostic, ChargeUnit.General),
        ("PRO-01", "Limpieza y profilaxis", 2500m, ProcedureCategory.Preventive, ChargeUnit.General),
        ("PRE-01", "Aplicación de flúor", 1000m, ProcedureCategory.Preventive, ChargeUnit.General),
        ("PRE-02", "Sellante de fosas y fisuras", 900m, ProcedureCategory.Preventive, ChargeUnit.PerTooth),
        ("RES-01", "Restauración con resina compuesta", 1800m, ProcedureCategory.Restorative, ChargeUnit.PerSurface),
        ("END-01", "Endodoncia unirradicular", 9000m, ProcedureCategory.Endodontics, ChargeUnit.PerTooth),
        ("END-02", "Endodoncia multirradicular", 14000m, ProcedureCategory.Endodontics, ChargeUnit.PerTooth),
        ("PER-01", "Raspado y alisado radicular (por cuadrante)", 3000m, ProcedureCategory.Periodontics, ChargeUnit.General),
        ("EXO-01", "Extracción simple", 2500m, ProcedureCategory.OralSurgery, ChargeUnit.PerTooth),
        ("EXO-02", "Extracción de cordal", 6000m, ProcedureCategory.OralSurgery, ChargeUnit.PerTooth),
        ("COR-01", "Corona de porcelana", 22000m, ProcedureCategory.Prosthodontics, ChargeUnit.PerTooth),
        ("ORT-01", "Control de ortodoncia", 2500m, ProcedureCategory.Orthodontics, ChargeUnit.General),
        ("EST-01", "Blanqueamiento dental", 12000m, ProcedureCategory.Cosmetic, ChargeUnit.General),
    ];

    /// <summary>Which demo procedure treats which odontogram finding (one click from the finding to the plan).</summary>
    private static readonly (string Code, ToothCondition Condition)[] DemoSuggestions =
    [
        ("RES-01", ToothCondition.Caries),
        ("RES-01", ToothCondition.Filling),
        ("RES-01", ToothCondition.Fracture),
        ("PRE-02", ToothCondition.Sealant),
        ("END-01", ToothCondition.RootCanal),
        ("END-02", ToothCondition.RootCanal),
        ("EXO-01", ToothCondition.Extraction),
        ("EXO-02", ToothCondition.Extraction),
        ("COR-01", ToothCondition.Crown),
    ];

    [LoggerMessage(Level = LogLevel.Information, Message = "Demo clinic: {Count} procedures in the catalog.")]
    private static partial void LogProceduresSeeded(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Demo clinic: {Chairs} chairs, working hours and {Count} appointments.")]
    private static partial void LogSchedulingSeeded(ILogger logger, int chairs, int count);
}
