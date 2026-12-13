using Dentology.Contracts.Dtos.Clinical;

namespace Dentology.Client.Features.Clinical;

/// <summary>
/// What the treatment screen edits: the note's text, its procedure lines and "no charge".
/// Knows whether it differs from the last saved version and turns itself into the save request.
/// </summary>
public sealed class NoteDraft
{
    public const int MaxQuantity = 32;
    public const int MaxProcedures = 50;

    private string _saved = string.Empty;

    public NoteDraft(ClinicalNoteDto note)
    {
        ArgumentNullException.ThrowIfNull(note);
        Reason = note.Reason ?? string.Empty;
        Findings = note.Findings ?? string.Empty;
        TreatmentDone = note.TreatmentDone ?? string.Empty;
        NoCharge = note.NoCharge;
        Lines = [.. note.Procedures.Select(Line.From)];
        Version = note.Version;
        _saved = Snapshot();
    }

    /// <summary>A procedure line; <c>Surfaces</c> ("MOD") only on per-surface procedures, sent as the request asks.</summary>
    public sealed record Line(Guid ProcedureId, string Code, string Name, int? Tooth, int Quantity, string? Surfaces = null)
    {
        public static Line From(NoteProcedureDto saved)
        {
            ArgumentNullException.ThrowIfNull(saved);

            // A per-surface line is saved with one unit per surface; the request sends quantity 1 and the letters.
            return new(saved.ProcedureId, saved.Code, saved.Name, saved.Tooth, saved.Surfaces is null ? saved.Quantity : 1, saved.Surfaces);
        }

        /// <summary>"46 · MOD", "46" or "—".</summary>
        public string ToothText => Tooth is { } tooth
            ? tooth.ToString(System.Globalization.CultureInfo.InvariantCulture) + (Surfaces is null ? null : " · " + Surfaces)
            : "—";

        /// <summary>Units charged: the surfaces of a per-surface line, else the quantity.</summary>
        public int Units => Surfaces?.Length ?? Quantity;
    }

    /// <summary>Surface letters in the order the API writes them.</summary>
    public const string SurfaceOrder = ToothSurfaceLetters.All;

    public string Reason { get; set; }

    public string Findings { get; set; }

    public string TreatmentDone { get; set; }

    public bool NoCharge { get; set; }

    public List<Line> Lines { get; }

    /// <summary>The version this draft was loaded at (sent back as the save's base version).</summary>
    public int Version { get; }

    public bool IsDirty => Snapshot() != _saved;

    public bool HasTreatment => !string.IsNullOrWhiteSpace(TreatmentDone);

    /// <summary>A note closes with at least one procedure, or as "no charge".</summary>
    public bool HasChargeDecision => Lines.Count > 0 || NoCharge;

    public SaveClinicalNoteRequest ToRequest() => new()
    {
        BaseVersion = Version,
        Reason = Blank(Reason),
        Findings = Blank(Findings),
        TreatmentDone = Blank(TreatmentDone),
        NoCharge = NoCharge,
        Procedures = [.. Lines.Select(l => new NoteProcedureRequest { ProcedureId = l.ProcedureId, Tooth = l.Tooth, Surfaces = l.Surfaces, Quantity = l.Quantity })],
    };

    /// <summary>FDI notation: quadrants 1–4 hold teeth 1–8, quadrants 5–8 (primary teeth) hold 1–5.</summary>
    public static bool IsValidTooth(int number)
    {
        var quadrant = number / 10;
        var tooth = number % 10;
        return quadrant switch
        {
            >= 1 and <= 4 => tooth is >= 1 and <= 8,
            >= 5 and <= 8 => tooth is >= 1 and <= 5,
            _ => false,
        };
    }

    private static string? Blank(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private string Snapshot()
        => string.Join(
            '\u001f',
            [Reason.Trim(), Findings.Trim(), TreatmentDone.Trim(), NoCharge.ToString(), .. Lines.Select(l => $"{l.ProcedureId}/{l.Tooth}/{l.Surfaces}/{l.Quantity}")]);
}
