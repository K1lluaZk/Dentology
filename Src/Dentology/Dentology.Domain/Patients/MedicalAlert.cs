using Dentology.Domain.Core;

namespace Dentology.Domain.Patients;

public enum AlertSeverity
{
    /// <summary>"Grave": e.g. an allergy that can be life-threatening.</summary>
    Severe,

    /// <summary>"Precaución": e.g. anticoagulants, needs care during treatment.</summary>
    Caution,
}

/// <summary>
/// Something every person treating the patient must see (allergy, anticoagulants, …).
/// Never deleted: when it no longer applies it is deactivated with a reason.
/// </summary>
public sealed class MedicalAlert : BaseEntity, IAuditedEntity
{
    public const int DescriptionMaxLength = 200;
    public const int ReasonMaxLength = 300;

    private MedicalAlert()
    {
    }

    public MedicalAlert(Guid patientId, string description, AlertSeverity severity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        var trimmed = description.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(trimmed.Length, DescriptionMaxLength, nameof(description));
        if (!Enum.IsDefined(severity))
        {
            throw new ArgumentOutOfRangeException(nameof(severity), severity, "Unknown severity.");
        }

        PatientId = patientId;
        Description = trimmed;
        Severity = severity;
    }

    public Guid PatientId { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public AlertSeverity Severity { get; private set; }

    public DateTime? DeactivatedAt { get; private set; }

    /// <summary>User id of who deactivated it.</summary>
    public string? DeactivatedBy { get; private set; }

    public string? DeactivationReason { get; private set; }

    public bool IsActive => DeactivatedAt is null;

    /// <summary>Marks the alert as no longer applying. Fails if it is already inactive.</summary>
    public void Deactivate(string reason, Guid? userId, DateTime utcNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        var trimmed = reason.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(trimmed.Length, ReasonMaxLength, nameof(reason));
        if (utcNow.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be in UTC.", nameof(utcNow));
        }

        if (!IsActive)
        {
            throw new InvalidOperationException("The alert is already inactive.");
        }

        DeactivatedAt = utcNow;
        DeactivatedBy = userId?.ToString();
        DeactivationReason = trimmed;
    }
}
