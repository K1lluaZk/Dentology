namespace Dentology.Domain.Patients;

/// <summary>
/// Dominican cédula: 11 digits, shown as 000-0000000-0. Stored as digits only.
/// Only the format is checked: some valid cédulas fail the check-digit formula.
/// </summary>
public static class NationalId
{
    public const int Length = 11;

    /// <summary>Digits only, or null when empty. Throws when it is not 11 digits.</summary>
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var digits = Digits(value);
        if (digits.Length != Length || value.Any(c => !char.IsDigit(c) && c is not '-' and not ' '))
        {
            throw new ArgumentException("A cédula has 11 digits (000-0000000-0).", nameof(value));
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
        return digits.Length == Length ? $"{digits[..3]}-{digits[3..10]}-{digits[10]}" : digits;
    }

    internal static string Digits(string value) => new([.. value.Where(char.IsDigit)]);
}
