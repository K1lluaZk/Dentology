using Dentology.Domain.Core;

namespace Dentology.Domain.Patients;

/// <summary>What the patient declares in the anamnesis. Blank answers are stored as null.</summary>
public sealed record MedicalHistoryContent(
    string? Diseases,
    string? Medications,
    string? Allergies,
    string? Surgeries,
    bool? IsPregnant,
    string? Habits,
    string? Notes)
{
    public const int MaxLength = 1000;

    /// <summary>Trims every answer and turns blanks into null, so equal answers compare equal.</summary>
    public MedicalHistoryContent Normalized() => new(
        Clean(Diseases),
        Clean(Medications),
        Clean(Allergies),
        Clean(Surgeries),
        IsPregnant,
        Clean(Habits),
        Clean(Notes));

    private static string? Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= MaxLength
            ? trimmed
            : throw new ArgumentException($"Answers have at most {MaxLength} characters.", nameof(value));
    }
}

/// <summary>
/// One version of a patient's anamnesis. Versions are never changed: every edit adds the next
/// version, so what the dentist knew on any date stays on record.
/// </summary>
public sealed class MedicalHistory : BaseEntity
{
    private MedicalHistory()
    {
    }

    private MedicalHistory(Guid patientId, int version, MedicalHistoryContent content)
    {
        PatientId = patientId;
        Version = version;
        Diseases = content.Diseases;
        Medications = content.Medications;
        Allergies = content.Allergies;
        Surgeries = content.Surgeries;
        IsPregnant = content.IsPregnant;
        Habits = content.Habits;
        Notes = content.Notes;
    }

    public Guid PatientId { get; private set; }

    /// <summary>1, 2, 3… per patient.</summary>
    public int Version { get; private set; }

    public string? Diseases { get; private set; }

    public string? Medications { get; private set; }

    public string? Allergies { get; private set; }

    public string? Surgeries { get; private set; }

    /// <summary>Null = not asked or not applicable.</summary>
    public bool? IsPregnant { get; private set; }

    public string? Habits { get; private set; }

    public string? Notes { get; private set; }

    public MedicalHistoryContent Content => new(Diseases, Medications, Allergies, Surgeries, IsPregnant, Habits, Notes);

    /// <summary>
    /// The version that follows <paramref name="current"/> (the first one when null), or null when the
    /// answers did not change, so saving twice does not add empty versions.
    /// </summary>
    public static MedicalHistory? Next(Guid patientId, MedicalHistory? current, MedicalHistoryContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (current is not null && current.PatientId != patientId)
        {
            throw new ArgumentException("The current version belongs to another patient.", nameof(current));
        }

        var normalized = content.Normalized();
        if (current?.Content == normalized)
        {
            return null;
        }

        return new MedicalHistory(patientId, (current?.Version ?? 0) + 1, normalized) { ClinicId = current?.ClinicId ?? default };
    }
}
