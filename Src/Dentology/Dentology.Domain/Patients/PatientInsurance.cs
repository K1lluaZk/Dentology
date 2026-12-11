using Dentology.Domain.Core;

namespace Dentology.Domain.Patients;

/// <summary>
/// A patient's coverage with one ARS. Changing insurer ends the current row and adds a new one,
/// so past coverage stays on record (it matters for billing).
/// </summary>
public sealed class PatientInsurance : BaseEntity, IAuditedEntity
{
    private PatientInsurance()
    {
    }

    internal PatientInsurance(Guid patientId, Guid insuranceProviderId, string? policyNumber)
    {
        PatientId = patientId;
        InsuranceProviderId = insuranceProviderId;
        PolicyNumber = string.IsNullOrWhiteSpace(policyNumber) ? null : policyNumber.Trim();
    }

    public Guid PatientId { get; private set; }

    public Guid InsuranceProviderId { get; private set; }

    public InsuranceProvider? InsuranceProvider { get; private set; }

    /// <summary>Policy or affiliate number printed on the insurance card.</summary>
    public string? PolicyNumber { get; private set; }

    /// <summary>When the coverage stopped being the patient's current one; null = current.</summary>
    public DateTime? EndedAt { get; private set; }

    public bool IsCurrent => EndedAt is null;

    internal void End(DateTime utcNow) => EndedAt ??= utcNow;
}
