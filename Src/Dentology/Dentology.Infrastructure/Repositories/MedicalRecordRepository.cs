using Dentology.Domain.Patients;
using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Infrastructure.Repositories;

/// <summary>Anamnesis versions and medical alerts. Goes through the tenant filter; never saves.</summary>
public sealed class MedicalRecordRepository(DentologyDbContext context) : IMedicalRecordRepository
{
    public async Task<IReadOnlyList<MedicalHistory>> GetHistoryAsync(Guid patientId, CancellationToken cancellationToken = default)
        => await context.MedicalHistories
            .Where(h => h.PatientId == patientId)
            .OrderByDescending(h => h.Version)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<MedicalHistory?> GetCurrentHistoryAsync(Guid patientId, CancellationToken cancellationToken = default)
        => context.MedicalHistories
            .Where(h => h.PatientId == patientId)
            .OrderByDescending(h => h.Version)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddHistoryAsync(MedicalHistory history, CancellationToken cancellationToken = default)
        => await context.MedicalHistories.AddAsync(history, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<MedicalAlert>> GetAlertsAsync(Guid patientId, bool includeInactive, CancellationToken cancellationToken = default)
    {
        var alerts = await context.MedicalAlerts
            .Where(a => a.PatientId == patientId && (includeInactive || a.DeactivatedAt == null))
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // A handful per patient: ordered here, where "Severe first" does not depend on how the enum is stored.
        return [.. alerts
            .OrderByDescending(a => a.IsActive)
            .ThenBy(a => a.Severity)
            .ThenByDescending(a => a.DeactivatedAt ?? a.CreatedAt)];
    }

    public Task<MedicalAlert?> GetAlertAsync(Guid patientId, Guid alertId, CancellationToken cancellationToken = default)
        => context.MedicalAlerts.FirstOrDefaultAsync(a => a.Id == alertId && a.PatientId == patientId, cancellationToken);

    public async Task AddAlertAsync(MedicalAlert alert, CancellationToken cancellationToken = default)
        => await context.MedicalAlerts.AddAsync(alert, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<Guid, int>> CountActiveAlertsAsync(IEnumerable<Guid> patientIds, CancellationToken cancellationToken = default)
    {
        var ids = patientIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, int>();
        }

        return await context.MedicalAlerts
            .Where(a => ids.Contains(a.PatientId) && a.DeactivatedAt == null)
            .GroupBy(a => a.PatientId)
            .Select(g => new { PatientId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.PatientId, x => x.Count, cancellationToken)
            .ConfigureAwait(false);
    }
}
