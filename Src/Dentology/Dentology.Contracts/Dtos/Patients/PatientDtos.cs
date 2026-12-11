using System.ComponentModel.DataAnnotations;

namespace Dentology.Contracts.Dtos.Patients;

/// <summary>
/// A row of the patient list. Cédula and phone come formatted (000-0000000-0, 809-555-0118).
/// <see cref="ActiveAlertCount"/>: medical alerts in force, so the list can mark the patient.
/// </summary>
public sealed record PatientListItemDto(
    Guid Id,
    string RecordNumber,
    string FullName,
    string? NationalId,
    string? Phone,
    string? InsuranceName,
    int? Age,
    int ActiveAlertCount = 0);

public sealed record EmergencyContactDto(string Name, string? Relationship, string Phone);

/// <summary>The patient's current coverage. No insurance = "Privado".</summary>
public sealed record PatientInsuranceDto(Guid InsuranceProviderId, string InsuranceName, string? PolicyNumber, DateTime Since);

public sealed record PatientDto(
    Guid Id,
    string RecordNumber,
    string FirstName,
    string LastName,
    string FullName,
    string? NationalId,
    DateOnly? BirthDate,
    int? Age,
    string? Sex,
    string? Phone,
    string? Email,
    string? Address,
    EmergencyContactDto? EmergencyContact,
    PatientInsuranceDto? Insurance,
    DateTime CreatedAt);

/// <summary>Create or edit a patient. Cédula and phones are accepted with or without dashes.</summary>
public sealed class SavePatientRequest
{
    [Required]
    [StringLength(100)]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string LastName { get; set; } = string.Empty;

    /// <summary>Optional (minors, foreigners). 11 digits.</summary>
    [StringLength(20)]
    public string? NationalId { get; set; }

    public DateOnly? BirthDate { get; set; }

    /// <summary>"Female", "Male" or null.</summary>
    [StringLength(16)]
    public string? Sex { get; set; }

    /// <summary>Required: reminders and confirmations go to this number. 10 digits.</summary>
    [Required]
    [StringLength(20)]
    public string Phone { get; set; } = string.Empty;

    [EmailAddress]
    [StringLength(256)]
    public string? Email { get; set; }

    [StringLength(500)]
    public string? Address { get; set; }

    [StringLength(200)]
    public string? EmergencyContactName { get; set; }

    [StringLength(50)]
    public string? EmergencyContactRelationship { get; set; }

    [StringLength(20)]
    public string? EmergencyContactPhone { get; set; }

    /// <summary>Null = no insurance ("Privado").</summary>
    public Guid? InsuranceProviderId { get; set; }

    [StringLength(50)]
    public string? PolicyNumber { get; set; }
}

/// <summary>Values of the ProblemDetails <c>code</c> field for patient requests.</summary>
public static class PatientErrorCodes
{
    /// <summary>Another patient of the clinic has this cédula. Extensions: <c>existingPatientId</c>, <c>existingRecordNumber</c>.</summary>
    public const string NationalIdTaken = "national_id_taken";

    public const string InvalidNationalId = "invalid_national_id";
    public const string InvalidPhone = "invalid_phone";
    public const string InvalidBirthDate = "invalid_birth_date";
    public const string InvalidSex = "invalid_sex";
    public const string InvalidInsuranceProvider = "invalid_insurance_provider";
    public const string IncompleteEmergencyContact = "incomplete_emergency_contact";
    public const string InsuranceProviderExists = "insurance_provider_exists";
}

public sealed record InsuranceProviderDto(Guid Id, string Name, bool IsActive);

public sealed class SaveInsuranceProviderRequest
{
    [Required]
    [StringLength(100)]
    public string Name { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
}
