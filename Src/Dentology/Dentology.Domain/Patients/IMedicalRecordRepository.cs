namespace Dentology.Domain.Patients;

/// <summary>Anamnesis versions and medical alerts of the current clinic's patients.</summary>
public interface IMedicalRecordRepository
{
    /// <summary>Every anamnesis version of the patient, newest first.</summary>
    Task<IReadOnlyList<MedicalHistory>> GetHistoryAsync(Guid patientId, CancellationToken cancellationToken = default);

    /// <summary>The newest anamnesis version, or null when none was recorded.</summary>
    Task<MedicalHistory?> GetCurrentHistoryAsync(Guid patientId, CancellationToken cancellationToken = default);

    Task AddHistoryAsync(MedicalHistory history, CancellationToken cancellationToken = default);

    /// <summary>The patient's alerts: active ones first (severe before caution), then the newest.</summary>
    Task<IReadOnlyList<MedicalAlert>> GetAlertsAsync(Guid patientId, bool includeInactive, CancellationToken cancellationToken = default);

    Task<MedicalAlert?> GetAlertAsync(Guid patientId, Guid alertId, CancellationToken cancellationToken = default);

    Task AddAlertAsync(MedicalAlert alert, CancellationToken cancellationToken = default);

    /// <summary>Number of active alerts per patient, for the given patients (patients without alerts are left out).</summary>
    Task<IReadOnlyDictionary<Guid, int>> CountActiveAlertsAsync(IEnumerable<Guid> patientIds, CancellationToken cancellationToken = default);
}
