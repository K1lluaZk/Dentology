using Dentology.Domain.Patients;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Persistence.Tests.Context;

public class MedicalRecordsTests
{
    private static MedicalHistoryContent Answers(string? medications) => new(null, medications, null, null, null, null, null);

    [Fact]
    public async Task SameVersionTwice_IsRejectedByTheDatabase()
    {
        using var context = TestDbContext.Create();
        var patient = new Patient(1, "Camila", "Vargas");
        context.Add(patient);
        var first = MedicalHistory.Next(patient.Id, null, Answers("Warfarina"))!;
        context.Add(first);
        await context.SaveChangesAsync();

        // Two people editing version 1 at the same time both produce a version 2.
        context.Add(MedicalHistory.Next(patient.Id, first, Answers("Ninguno"))!);
        context.Add(MedicalHistory.Next(patient.Id, first, Answers("Aspirina"))!);

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task Alerts_KeepSeverityAndDeactivation()
    {
        using var context = TestDbContext.Create();
        var patient = new Patient(1, "Camila", "Vargas");
        var alert = new MedicalAlert(patient.Id, "Alergia a la penicilina", AlertSeverity.Severe);
        context.AddRange(patient, alert);
        await context.SaveChangesAsync();

        alert.Deactivate("Prueba negativa", context.CurrentUser.UserId, TestDbContext.Now);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var saved = await context.MedicalAlerts.SingleAsync();
        Assert.Equal(AlertSeverity.Severe, saved.Severity);
        Assert.False(saved.IsActive);
        Assert.Equal("Prueba negativa", saved.DeactivationReason);
        Assert.Equal(context.CurrentUser.ClinicId, saved.ClinicId);
    }
}
