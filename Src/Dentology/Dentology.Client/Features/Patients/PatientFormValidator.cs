using System.ComponentModel.DataAnnotations;
using Dentology.Contracts.Dtos.Patients;

namespace Dentology.Client.Features.Patients;

/// <summary>
/// Client-side checks of the patient form, mirroring the API's rules, so mistakes show next to the
/// field before sending. Returns resource keys of the Spanish messages, per field.
/// </summary>
public static class PatientFormValidator
{
    public static Dictionary<string, string> Validate(SavePatientRequest form, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(form);
        var errors = new Dictionary<string, string>();

        if (string.IsNullOrWhiteSpace(form.FirstName))
        {
            errors[nameof(form.FirstName)] = "PatientForm_Error_FirstName";
        }

        if (string.IsNullOrWhiteSpace(form.LastName))
        {
            errors[nameof(form.LastName)] = "PatientForm_Error_LastName";
        }

        if (!string.IsNullOrWhiteSpace(form.NationalId) && !HasDigits(form.NationalId, 11, allowCountryCode: false))
        {
            errors[nameof(form.NationalId)] = "PatientForm_Error_NationalId";
        }

        if (string.IsNullOrWhiteSpace(form.Phone) || !HasDigits(form.Phone, 10, allowCountryCode: true))
        {
            errors[nameof(form.Phone)] = "PatientForm_Error_Phone";
        }

        if (!string.IsNullOrWhiteSpace(form.Email) && !new EmailAddressAttribute().IsValid(form.Email))
        {
            errors[nameof(form.Email)] = "PatientForm_Error_Email";
        }

        if (form.BirthDate is { } birth && (birth > today || birth < today.AddYears(-130)))
        {
            errors[nameof(form.BirthDate)] = "PatientForm_Error_BirthDate";
        }

        var anyContact = !string.IsNullOrWhiteSpace(form.EmergencyContactName)
            || !string.IsNullOrWhiteSpace(form.EmergencyContactPhone)
            || !string.IsNullOrWhiteSpace(form.EmergencyContactRelationship);
        if (anyContact && string.IsNullOrWhiteSpace(form.EmergencyContactName))
        {
            errors[nameof(form.EmergencyContactName)] = "PatientForm_Error_EmergencyName";
        }

        if (anyContact && (string.IsNullOrWhiteSpace(form.EmergencyContactPhone)
            || !HasDigits(form.EmergencyContactPhone, 10, allowCountryCode: true)))
        {
            errors[nameof(form.EmergencyContactPhone)] = "PatientForm_Error_Phone";
        }

        return errors;
    }

    /// <summary>Exactly <paramref name="count"/> digits, allowing dashes, spaces and (for phones) +1 and parentheses.</summary>
    private static bool HasDigits(string value, int count, bool allowCountryCode)
    {
        var allowed = allowCountryCode ? "- ()+" : "- ";
        if (value.Any(c => !char.IsDigit(c) && !allowed.Contains(c, StringComparison.Ordinal)))
        {
            return false;
        }

        var digits = value.Count(char.IsDigit);
        return digits == count || (allowCountryCode && digits == count + 1 && value.TrimStart('+', ' ', '(').StartsWith('1'));
    }
}
