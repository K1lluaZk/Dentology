using Dentology.Contracts.Dtos.Clinical;

namespace Dentology.Client.Features.Clinical;

/// <summary>
/// The chart the odontogram screen edits: its marks and dentition. Adding a mark follows the API's rules
/// (surfaces where the condition needs them, one condition per tooth and status, a missing tooth has nothing else)
/// and the draft knows whether it differs from the version it was loaded from.
/// </summary>
public sealed class OdontogramDraft
{
    public const string SurfaceOrder = ToothSurfaceLetters.All;

    private readonly string _saved;

    public OdontogramDraft(OdontogramDto chart)
    {
        ArgumentNullException.ThrowIfNull(chart);
        Dentition = chart.Dentition;
        Marks = [.. chart.Marks];
        Version = chart.Version;
        _saved = Snapshot();
    }

    public string Dentition { get; set; }

    public List<ToothMarkDto> Marks { get; }

    /// <summary>What changed in this version, in the dentist's words.</summary>
    public string Note { get; set; } = string.Empty;

    /// <summary>The version this draft was loaded at (sent back as the save's base version).</summary>
    public int Version { get; }

    /// <summary>The note alone does not make a new version.</summary>
    public bool IsDirty => Snapshot() != _saved;

    public int Findings => Marks.Count(m => m.Status == MarkStatuses.Finding);

    public int Done => Marks.Count(m => m.Status == MarkStatuses.Done);

    public IReadOnlyList<ToothMarkDto> MarksOf(int tooth) => [.. Marks.Where(m => m.Tooth == tooth)];

    public bool IsMissing(int tooth) => Marks.Any(m => m.Tooth == tooth && m.Condition == ToothConditionNames.Missing);

    /// <summary>
    /// Adds a mark and returns null, or returns the resource key of the problem. The same condition and status on
    /// a tooth is merged (surfaces joined); marking a tooth missing replaces its other marks.
    /// </summary>
    public string? Add(int tooth, string condition, string status, string? surfaces, string? note)
    {
        if (!NoteDraft.IsValidTooth(tooth))
        {
            return "Odontogram_Error_Tooth";
        }

        var letters = Sorted(surfaces);
        if (ToothConditionNames.NeedsSurfaces(condition) && letters is null)
        {
            return "Odontogram_Error_Surfaces";
        }

        if (ToothConditionNames.IsWholeTooth(condition))
        {
            letters = null;
        }

        if (condition == ToothConditionNames.Missing)
        {
            Marks.RemoveAll(m => m.Tooth == tooth);
        }
        else if (IsMissing(tooth))
        {
            return "Odontogram_Error_Missing";
        }

        var cleanNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        var same = Marks.FindIndex(m => m.Tooth == tooth && m.Condition == condition && m.Status == status);
        if (same >= 0)
        {
            var old = Marks[same];
            Marks[same] = old with { Surfaces = letters is null ? old.Surfaces : Sorted(old.Surfaces + letters), Note = cleanNote ?? old.Note };
            return null;
        }

        Marks.Add(new ToothMarkDto(tooth, letters, condition, status, cleanNote));
        return null;
    }

    public void Remove(ToothMarkDto mark) => Marks.Remove(mark);

    public SaveOdontogramRequest ToRequest(Guid? appointmentId) => new()
    {
        BaseVersion = Version,
        Dentition = Dentition,
        AppointmentId = appointmentId,
        Note = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim(),
        Marks = [.. Marks.Select(m => new ToothMarkRequest { Tooth = m.Tooth, Surfaces = m.Surfaces, Condition = m.Condition, Status = m.Status, Note = m.Note })],
    };

    /// <summary>The letters in the order M, O, D, V, L without repeats; null when there are none.</summary>
    public static string? Sorted(string? surfaces)
    {
        if (string.IsNullOrEmpty(surfaces))
        {
            return null;
        }

        var upper = surfaces.ToUpperInvariant();
        var sorted = new string([.. SurfaceOrder.Where(upper.Contains)]);
        return sorted.Length == 0 ? null : sorted;
    }

    private string Snapshot()
        => Dentition + "|" + string.Join(
            ';',
            Marks.Select(m => $"{m.Tooth}/{m.Condition}/{m.Status}/{m.Surfaces}/{m.Note}").Order(StringComparer.Ordinal));
}
