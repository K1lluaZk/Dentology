namespace Dentology.Domain.Clinical;

/// <summary>The three plain-text fields of a clinical note. Blanks are stored as null.</summary>
public sealed record ClinicalNoteContent(string? Reason, string? Findings, string? TreatmentDone)
{
    public const int MaxLength = 4000;

    public ClinicalNoteContent Normalized() => new(Clean(Reason), Clean(Findings), Clean(TreatmentDone));

    private static string? Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= MaxLength
            ? trimmed
            : throw new ArgumentException($"Note fields have at most {MaxLength} characters.", nameof(value));
    }
}
