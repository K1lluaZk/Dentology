using System.Globalization;
using System.Text;

namespace Dentology.Domain.Patients;

/// <summary>
/// Upper case without accents, so "peña", "PENA" and "Peña" find the same patient
/// (SQLite's LIKE ignores case only for ASCII).
/// </summary>
public static class SearchText
{
    public static string Normalize(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToUpperInvariant(c));
            }
        }

        return string.Join(' ', builder.ToString().Normalize(NormalizationForm.FormC)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
