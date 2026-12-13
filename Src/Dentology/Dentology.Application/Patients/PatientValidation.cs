using Dentology.Contracts.Dtos.Patients;
using Dentology.Domain.Patients;

namespace Dentology.Application.Patients;

/// <summary>A patient's fields once they passed <see cref="PatientValidation"/>, normalized for the domain.</summary>
internal sealed record ValidPatientDetails(string? NationalId, Sex? Sex, EmergencyContact? EmergencyContact);

/// <summary>
/// The rules the domain would reject, as error codes (<see cref="PatientErrorCodes"/>), shared by the patient
/// form and the patient import so both accept exactly the same data.
/// </summary>
internal static class PatientValidation
{
    /// <summary>The first broken rule's code, or null with the normalized details.</summary>
    public static string? Check(SavePatientRequest request, DateOnly today, out ValidPatientDetails? details)
    {
        details = null;
        if (!NationalId.IsValid(request.NationalId))
        {
            return PatientErrorCodes.InvalidNationalId;
        }

        if (string.IsNullOrWhiteSpace(request.Phone) || !PhoneNumber.IsValid(request.Phone))
        {
            return PatientErrorCodes.InvalidPhone;
        }

        if (request.BirthDate is { } birth && (birth > today || birth < today.AddYears(-130)))
        {
            return PatientErrorCodes.InvalidBirthDate;
        }

        Sex? sex = null;
        if (!string.IsNullOrEmpty(request.Sex))
        {
            if (!Enum.GetNames<Sex>().Contains(request.Sex))
            {
                return PatientErrorCodes.InvalidSex;
            }

            sex = Enum.Parse<Sex>(request.Sex);
        }

        EmergencyContact? contact = null;
        var hasName = !string.IsNullOrWhiteSpace(request.EmergencyContactName);
        var hasPhone = !string.IsNullOrWhiteSpace(request.EmergencyContactPhone);
        if (hasName || hasPhone || !string.IsNullOrWhiteSpace(request.EmergencyContactRelationship))
        {
            if (!hasName || !hasPhone || !PhoneNumber.IsValid(request.EmergencyContactPhone))
            {
                return PatientErrorCodes.IncompleteEmergencyContact;
            }

            contact = new EmergencyContact(request.EmergencyContactName!, request.EmergencyContactRelationship, request.EmergencyContactPhone!);
        }

        details = new ValidPatientDetails(NationalId.Normalize(request.NationalId), sex, contact);
        return null;
    }
}
