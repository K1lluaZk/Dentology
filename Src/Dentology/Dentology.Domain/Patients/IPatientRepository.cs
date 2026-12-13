using Dentology.Domain.Repository;

namespace Dentology.Domain.Patients;

/// <summary>
/// Search criteria for the patient list. <see cref="Text"/> matches name, cédula or phone;
/// <see cref="WithMedicalAlerts"/> keeps only patients with an active medical alert.
/// </summary>
public sealed record PatientSearch(
    string? Text,
    Guid? InsuranceProviderId,
    bool WithoutInsurance,
    int Page,
    int PageSize,
    bool WithMedicalAlerts = false);

/// <summary>What identifies an existing patient when importing: cédula, or name and phone.</summary>
public sealed record PatientKey(int RecordNumber, string? NationalId, string SearchName, string? Phone);

public interface IPatientRepository : IRepository<Patient>
{
    /// <summary>The patient with its insurances (and their providers).</summary>
    Task<Patient?> GetWithInsuranceAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>One page of patients (with insurances), ordered by name, and the total count.</summary>
    Task<(IReadOnlyList<Patient> Items, int Total)> SearchAsync(PatientSearch search, CancellationToken cancellationToken = default);

    /// <summary>The clinic's patient with this cédula (digits), if any, other than <paramref name="exceptPatientId"/>.</summary>
    Task<Patient?> FindByNationalIdAsync(string nationalId, Guid? exceptPatientId = null, CancellationToken cancellationToken = default);

    /// <summary>The clinic's patients with these ids (unknown ids are left out).</summary>
    Task<IReadOnlyList<Patient>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default);

    /// <summary>The keys of every patient of the clinic, deactivated ones included (patient import).</summary>
    Task<IReadOnlyList<PatientKey>> GetKeysAsync(CancellationToken cancellationToken = default);

    /// <summary>Next clinical record number of the current clinic.</summary>
    Task<int> NextRecordNumberAsync(CancellationToken cancellationToken = default);
}
