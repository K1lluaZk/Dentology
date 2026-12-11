using System.ComponentModel.DataAnnotations;

namespace Dentology.Contracts.Dtos.Patients;

/// <summary>One anamnesis version. <see cref="RecordedBy"/> is the author's name.</summary>
public sealed record MedicalHistoryDto(
    Guid Id,
    int Version,
    string? Diseases,
    string? Medications,
    string? Allergies,
    string? Surgeries,
    bool? IsPregnant,
    string? Habits,
    string? Notes,
    DateTime RecordedAt,
    string? RecordedBy);

/// <summary>
/// Saves the anamnesis as a new version. <see cref="BaseVersion"/> is the version the form was
/// opened on (0 = none yet): if someone saved in between, the API answers 409 instead of overwriting.
/// </summary>
public sealed class SaveMedicalHistoryRequest
{
    public const int MaxLength = 1000;

    [Range(0, int.MaxValue)]
    public int BaseVersion { get; set; }

    [MaxLength(MaxLength)]
    public string? Diseases { get; set; }

    [MaxLength(MaxLength)]
    public string? Medications { get; set; }

    [MaxLength(MaxLength)]
    public string? Allergies { get; set; }

    [MaxLength(MaxLength)]
    public string? Surgeries { get; set; }

    public bool? IsPregnant { get; set; }

    [MaxLength(MaxLength)]
    public string? Habits { get; set; }

    [MaxLength(MaxLength)]
    public string? Notes { get; set; }
}

/// <summary>Severity names used by the API: "Severe" (Grave) and "Caution" (Precaución).</summary>
public static class AlertSeverities
{
    public const string Severe = "Severe";
    public const string Caution = "Caution";
}

public sealed record MedicalAlertDto(
    Guid Id,
    string Description,
    string Severity,
    bool IsActive,
    DateTime CreatedAt,
    string? CreatedBy,
    DateTime? DeactivatedAt,
    string? DeactivatedBy,
    string? DeactivationReason);

public sealed class CreateMedicalAlertRequest
{
    [Required(AllowEmptyStrings = false)]
    [MaxLength(200)]
    public string Description { get; set; } = string.Empty;

    [Required(AllowEmptyStrings = false)]
    public string Severity { get; set; } = string.Empty;
}

public sealed class DeactivateMedicalAlertRequest
{
    [Required(AllowEmptyStrings = false)]
    [MaxLength(300)]
    public string Reason { get; set; } = string.Empty;
}

public static class MedicalRecordErrorCodes
{
    /// <summary>Someone saved a newer anamnesis version after the form was opened.</summary>
    public const string MedicalHistoryOutdated = "medical_history_outdated";
    public const string InvalidAlertSeverity = "invalid_alert_severity";
    public const string AlertAlreadyInactive = "alert_already_inactive";
}
