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
        var problems = Problems(request, today, out details);
        return problems.Count > 0 ? problems[0] : null;
    }

    /// <summary>Every broken rule's code, in field order; empty with the normalized details.</summary>
    public static IReadOnlyList<string> Problems(SavePatientRequest request, DateOnly today, out ValidPatientDetails? details)
    {
        details = null;
        var problems = new List<string>();
        if (!NationalId.IsValid(request.NationalId))
        {
            problems.Add(PatientErrorCodes.InvalidNationalId);
        }

        if (string.IsNullOrWhiteSpace(request.Phone) || !PhoneNumber.IsValid(request.Phone))
        {
            problems.Add(PatientErrorCodes.InvalidPhone);
        }

        if (request.BirthDate is { } birth && (birth > today || birth < today.AddYears(-130)))
        {
            problems.Add(PatientErrorCodes.InvalidBirthDate);
        }

        Sex? sex = null;
        if (!string.IsNullOrEmpty(request.Sex))
        {
            if (Enum.GetNames<Sex>().Contains(request.Sex))
            {
                sex = Enum.Parse<Sex>(request.Sex);
            }
            else
            {
                problems.Add(PatientErrorCodes.InvalidSex);
            }
        }

        EmergencyContact? contact = null;
        var hasName = !string.IsNullOrWhiteSpace(request.EmergencyContactName);
        var hasPhone = !string.IsNullOrWhiteSpace(request.EmergencyContactPhone);
        if (hasName || hasPhone || !string.IsNullOrWhiteSpace(request.EmergencyContactRelationship))
        {
            if (!hasName || !hasPhone || !PhoneNumber.IsValid(request.EmergencyContactPhone))
            {
                problems.Add(PatientErrorCodes.IncompleteEmergencyContact);
            }
            else
            {
                contact = new EmergencyContact(request.EmergencyContactName!, request.EmergencyContactRelationship, request.EmergencyContactPhone!);
            }
        }

        if (problems.Count == 0)
        {
            details = new ValidPatientDetails(NationalId.Normalize(request.NationalId), sex, contact);
        }

        return problems;
    }
}
