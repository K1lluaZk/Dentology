using Dentology.Contracts.Dtos.Patients;
using Dentology.Domain.Patients;

namespace Dentology.Application.Patients;

internal static class PatientMappings
{
    public static PatientListItemDto ToListItem(this Patient patient, DateOnly today, int activeAlertCount) => new(
        patient.Id,
        Patient.FormatRecordNumber(patient.RecordNumber),
        patient.FullName,
        patient.NationalId is { } id ? NationalId.Format(id) : null,
        patient.Phone is { } phone ? PhoneNumber.Format(phone) : null,
        patient.CurrentInsurance?.InsuranceProvider?.Name,
        patient.AgeOn(today),
        activeAlertCount);

    public static PatientDto ToDto(this Patient patient, DateOnly today) => new(
        patient.Id,
        Patient.FormatRecordNumber(patient.RecordNumber),
        patient.FirstName,
        patient.LastName,
        patient.FullName,
        patient.NationalId is { } id ? NationalId.Format(id) : null,
        patient.BirthDate,
        patient.AgeOn(today),
        patient.Sex?.ToString(),
        patient.Phone is { } phone ? PhoneNumber.Format(phone) : null,
        patient.Email,
        patient.Address,
        patient.EmergencyContact is { } contact
            ? new EmergencyContactDto(contact.Name, contact.Relationship, PhoneNumber.Format(contact.Phone))
            : null,
        patient.CurrentInsurance is { InsuranceProvider: { } provider } insurance
            ? new PatientInsuranceDto(provider.Id, provider.Name, insurance.PolicyNumber, insurance.CreatedAt)
            : null,
        patient.CreatedAt);

    public static InsuranceProviderDto ToDto(this InsuranceProvider provider) => new(provider.Id, provider.Name, provider.IsActive);
}
