namespace Dentology.Domain.Patients;

/// <summary>
/// Dominican phone numbers (809, 829, 849): 10 digits, shown as 809-555-0118. Stored as digits only.
/// A leading country code 1 is dropped.
/// </summary>
public static class PhoneNumber
{
    public const int Length = 10;

    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var digits = NationalId.Digits(value);
        if (digits.Length == Length + 1 && digits[0] == '1')
        {
            digits = digits[1..];
        }

        if (digits.Length != Length || value.Any(c => !char.IsDigit(c) && c is not '-' and not ' ' and not '(' and not ')' and not '+'))
        {
            throw new ArgumentException("A phone number has 10 digits (809-555-0118).", nameof(value));
        }

        return digits;
    }

    public static bool IsValid(string? value)
    {
        try
        {
            Normalize(value);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public static string Format(string digits)
    {
        ArgumentNullException.ThrowIfNull(digits);
        return digits.Length == Length ? $"{digits[..3]}-{digits[3..6]}-{digits[6..]}" : digits;
    }
}
