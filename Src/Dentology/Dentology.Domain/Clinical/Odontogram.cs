using Dentology.Domain.Core;

namespace Dentology.Domain.Clinical;

/// <summary>Which teeth the chart shows. FDI numbers of both sets are valid whatever is shown.</summary>
public enum Dentition
{
    Permanent,
    Primary,
    Mixed,
}

/// <summary>What is marked on a tooth.</summary>
public enum ToothCondition
{
    Caries,
    Filling,
    Sealant,
    Fracture,
    Crown,
    RootCanal,
    Implant,
    Missing,
    Extraction,
    Other,
}

/// <summary>Red on the chart: still to treat. Blue: already done (here or before the patient came).</summary>
public enum MarkStatus
{
    Finding,
    Done,
}

/// <summary>Whether a condition is marked on surfaces, on the whole tooth, or either.</summary>
public enum SurfaceRule
{
    Surfaces,
    WholeTooth,
    Either,
}

public static class ToothConditions
{
    public static SurfaceRule RuleFor(ToothCondition condition) => condition switch
    {
        ToothCondition.Caries or ToothCondition.Filling or ToothCondition.Sealant => SurfaceRule.Surfaces,
        ToothCondition.Fracture or ToothCondition.Other => SurfaceRule.Either,
        _ => SurfaceRule.WholeTooth,
    };
}

/// <summary>One mark of the chart: a condition on a tooth (and its surfaces, when the condition uses them).</summary>
public sealed class ToothMark
{
    public const int NoteMaxLength = 200;

    private const ToothSurfaces AllSurfaces =
        ToothSurfaces.Mesial | ToothSurfaces.Occlusal | ToothSurfaces.Distal | ToothSurfaces.Vestibular | ToothSurfaces.Lingual;

    private ToothMark()
    {
    }

    public ToothMark(int tooth, ToothSurfaces surfaces, ToothCondition condition, MarkStatus status, string? note = null)
    {
        if (!Clinical.Tooth.IsValidFdi(tooth))
        {
            throw new ArgumentOutOfRangeException(nameof(tooth), "Teeth use FDI numbers (11–48, 51–85).");
        }

        if (!Enum.IsDefined(condition))
        {
            throw new ArgumentOutOfRangeException(nameof(condition));
        }

        if (!Enum.IsDefined(status))
        {
            throw new ArgumentOutOfRangeException(nameof(status));
        }

        if ((surfaces & ~AllSurfaces) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(surfaces));
        }

        switch (ToothConditions.RuleFor(condition))
        {
            case SurfaceRule.Surfaces when surfaces == ToothSurfaces.None:
                throw new ArgumentException($"{condition} is marked on surfaces.", nameof(surfaces));
            case SurfaceRule.WholeTooth when surfaces != ToothSurfaces.None:
                throw new ArgumentException($"{condition} is marked on the whole tooth.", nameof(surfaces));
        }

        var clean = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(clean?.Length ?? 0, NoteMaxLength, nameof(note));
        Tooth = tooth;
        Surfaces = surfaces;
        Condition = condition;
        Status = status;
        Note = clean;
    }

    /// <summary>FDI number.</summary>
    public int Tooth { get; private set; }

    /// <summary>None means the whole tooth.</summary>
    public ToothSurfaces Surfaces { get; private set; }

    public ToothCondition Condition { get; private set; }

    public MarkStatus Status { get; private set; }

    public string? Note { get; private set; }

    /// <summary>Text that is equal for equal marks (used to tell whether a chart changed).</summary>
    internal string Key => $"{Tooth}/{Condition}/{Status}/{(int)Surfaces}/{Note}";
}

/// <summary>
/// One version of a patient's odontogram: the whole chart as it was saved. Versions are never changed;
/// every save adds the next one, so the chart of any date stays on record (work plan §10).
/// </summary>
public sealed class OdontogramVersion : BaseEntity, IAuditedEntity
{
    public const int MaxMarks = 300;
    public const int NoteMaxLength = 500;

    private readonly List<ToothMark> _marks = [];

    private OdontogramVersion()
    {
    }

    public Guid PatientId { get; private set; }

    /// <summary>1, 2, 3… per patient.</summary>
    public int Number { get; private set; }

    /// <summary>When it was saved (UTC).</summary>
    public DateTime RecordedAt { get; private set; }

    public Dentition Dentition { get; private set; }

    /// <summary>The visit it was charted in, when it was charted from one.</summary>
    public Guid? AppointmentId { get; private set; }

    /// <summary>What changed or why, in the dentist's words.</summary>
    public string? Note { get; private set; }

    public IReadOnlyList<ToothMark> Marks => _marks;

    /// <summary>
    /// The version that follows <paramref name="current"/> with these marks, or null when neither the marks nor the
    /// dentition changed (saving the same chart twice adds nothing).
    /// </summary>
    public static OdontogramVersion? Next(
        Guid patientId,
        OdontogramVersion? current,
        Dentition dentition,
        IReadOnlyList<ToothMark> marks,
        Guid? appointmentId,
        string? note,
        DateTime recordedAt)
    {
        ArgumentNullException.ThrowIfNull(marks);
        if (current is not null && current.PatientId != patientId)
        {
            throw new ArgumentException("The current version belongs to another patient.", nameof(current));
        }

        if (!Enum.IsDefined(dentition))
        {
            throw new ArgumentOutOfRangeException(nameof(dentition));
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThan(marks.Count, MaxMarks, nameof(marks));
        EnsureConsistent(marks);
        var cleanNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cleanNote?.Length ?? 0, NoteMaxLength, nameof(note));

        var ordered = marks.OrderBy(m => m.Tooth).ThenBy(m => m.Condition).ThenBy(m => m.Status).ToList();
        if (current is not null
            && current.Dentition == dentition
            && current._marks.Select(m => m.Key).SequenceEqual(ordered.Select(m => m.Key), StringComparer.Ordinal))
        {
            return null;
        }

        var version = new OdontogramVersion
        {
            PatientId = patientId,
            Number = (current?.Number ?? 0) + 1,
            RecordedAt = recordedAt,
            Dentition = dentition,
            AppointmentId = appointmentId,
            Note = cleanNote,
        };
        version._marks.AddRange(ordered);
        return version;
    }

    /// <summary>
    /// A condition appears once per tooth and status, and a missing tooth has no other marks.
    /// </summary>
    public static void EnsureConsistent(IReadOnlyList<ToothMark> marks)
    {
        ArgumentNullException.ThrowIfNull(marks);
        foreach (var tooth in marks.GroupBy(m => m.Tooth))
        {
            if (tooth.GroupBy(m => (m.Condition, m.Status)).Any(g => g.Count() > 1))
            {
                throw new ArgumentException($"Tooth {tooth.Key} has the same condition twice.", nameof(marks));
            }

            if (tooth.Any(m => m.Condition == ToothCondition.Missing) && tooth.Count() > 1)
            {
                throw new ArgumentException($"Tooth {tooth.Key} is missing: it has no other marks.", nameof(marks));
            }
        }
    }
}
