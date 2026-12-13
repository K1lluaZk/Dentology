using System.ComponentModel.DataAnnotations;

namespace Dentology.Contracts.Dtos.Clinical;

/// <summary>Catalog categories as the API names them.</summary>
public static class ProcedureCategories
{
    public const string Diagnostic = "Diagnostic";
    public const string Preventive = "Preventive";
    public const string Restorative = "Restorative";
    public const string Endodontics = "Endodontics";
    public const string Periodontics = "Periodontics";
    public const string OralSurgery = "OralSurgery";
    public const string Prosthodontics = "Prosthodontics";
    public const string Orthodontics = "Orthodontics";
    public const string Cosmetic = "Cosmetic";
    public const string Other = "Other";

    public static readonly IReadOnlyList<string> All =
        [Diagnostic, Preventive, Restorative, Endodontics, Periodontics, OralSurgery, Prosthodontics, Orthodontics, Cosmetic, Other];
}

/// <summary>How a procedure is priced on a note, as the API names it.</summary>
public static class ChargeUnits
{
    /// <summary>Per unit; the tooth is optional and the quantity free.</summary>
    public const string General = "General";

    /// <summary>One line per tooth; the tooth is required.</summary>
    public const string PerTooth = "PerTooth";

    /// <summary>Tooth and surfaces required; the price is per surface.</summary>
    public const string PerSurface = "PerSurface";

    public static readonly IReadOnlyList<string> All = [General, PerTooth, PerSurface];
}

/// <summary>Surfaces are written as letters M, O, D, V, L ("MOD").</summary>
public static class ToothSurfaceLetters
{
    public const string All = "MODVL";
}

/// <summary>A branch that charges a different price than the base price.</summary>
public sealed record ProcedureBranchPriceDto(Guid BranchId, decimal Price);

/// <summary>
/// A procedure of the clinic's catalog. <c>Price</c> is the base price in DOP (per tooth or surface when the unit
/// says so); <c>BranchPrices</c> lists the branches that charge something else.
/// </summary>
public sealed record ProcedureDto(
    Guid Id,
    string Code,
    string Name,
    string Category,
    string ChargeUnit,
    decimal Price,
    bool IsActive,
    IReadOnlyList<ProcedureBranchPriceDto> BranchPrices)
{
    /// <summary>Odontogram conditions ("Caries"…) whose findings it treats: one click turns them into plan items.</summary>
    public IReadOnlyList<string> SuggestedFor { get; init; } = [];

    /// <summary>The price at a branch: its own, else the base price.</summary>
    public decimal PriceAt(Guid branchId)
        => BranchPrices.FirstOrDefault(p => p.BranchId == branchId)?.Price ?? Price;
}

public sealed class ProcedureBranchPriceRequest
{
    public Guid BranchId { get; set; }

    [Range(typeof(decimal), "0", "10000000")]
    public decimal Price { get; set; }
}

public sealed class SaveProcedureRequest
{
    [Required(AllowEmptyStrings = false)]
    [MaxLength(20)]
    public string Code { get; set; } = string.Empty;

    [Required(AllowEmptyStrings = false)]
    [MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    [Required(AllowEmptyStrings = false)]
    [MaxLength(24)]
    public string Category { get; set; } = ProcedureCategories.Other;

    [Required(AllowEmptyStrings = false)]
    [MaxLength(16)]
    public string ChargeUnit { get; set; } = ChargeUnits.General;

    [Range(typeof(decimal), "0", "10000000")]
    public decimal Price { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Branch prices; a branch left out charges the base price.</summary>
    [MaxLength(50)]
    public List<ProcedureBranchPriceRequest> BranchPrices { get; set; } = [];

    /// <summary>Odontogram conditions whose findings this procedure treats (e.g. "Caries").</summary>
    [MaxLength(10)]
    public List<string> SuggestedFor { get; set; } = [];
}

/// <summary>
/// A procedure line of a note: catalog code, name and the branch's price as they were when saved.
/// <c>Surfaces</c> ("MOD") only on per-surface lines, whose <c>Quantity</c> is the number of surfaces.
/// </summary>
public sealed record NoteProcedureDto(
    Guid ProcedureId,
    string Code,
    string Name,
    int? Tooth,
    string? Surfaces,
    int Quantity,
    decimal UnitPrice,
    decimal Amount)
{
    /// <summary>The treatment-plan item this line does, if it comes from a plan.</summary>
    public Guid? PlanItemId { get; init; }

    /// <summary>The plan's number (PT-00001) when the line comes from a plan.</summary>
    public string? PlanNumber { get; init; }
}

/// <summary>A correction added after closing. Times are the branch's local time.</summary>
public sealed record ClinicalNoteAddendumDto(Guid Id, string Text, DateTime AddedAt, string? AddedBy);

/// <summary>
/// The clinical note of an appointment. <c>Id</c> is null (and <c>Version</c> 0) while nothing was saved yet.
/// Times are the branch's local time; <c>Now</c> is the branch's clock when the note was served (for the chair timer).
/// </summary>
public sealed record ClinicalNoteDto(
    Guid? Id,
    Guid AppointmentId,
    string AppointmentNumber,
    DateTime AppointmentStart,
    Guid PatientId,
    Guid DentistId,
    string DentistName,
    string Status,
    string? Reason,
    string? Findings,
    string? TreatmentDone,
    bool NoCharge,
    IReadOnlyList<NoteProcedureDto> Procedures,
    decimal Total,
    int Version,
    DateTime? SavedAt,
    DateTime? ClosedAt,
    string? ClosedBy,
    IReadOnlyList<ClinicalNoteAddendumDto> Addenda,
    DateTime Now);

public sealed class NoteProcedureRequest
{
    public Guid ProcedureId { get; set; }

    /// <summary>FDI number (11–48 permanent, 51–85 primary), or null.</summary>
    [Range(11, 85)]
    public int? Tooth { get; set; }

    /// <summary>Letters M, O, D, V, L for per-surface procedures ("MOD"); null otherwise.</summary>
    [MaxLength(10)]
    public string? Surfaces { get; set; }

    /// <summary>Free for general procedures; 1 for per-tooth and per-surface ones.</summary>
    [Range(1, 32)]
    public int Quantity { get; set; } = 1;

    /// <summary>
    /// An approved item of one of the patient's plans done in this visit. The line then copies the item (procedure,
    /// tooth, surfaces, quantity and approved price) and the other fields are ignored.
    /// </summary>
    public Guid? PlanItemId { get; set; }
}

/// <summary>Saves the draft. <c>BaseVersion</c> is the version the screen loaded (0 = new note).</summary>
public sealed class SaveClinicalNoteRequest
{
    [Range(0, int.MaxValue)]
    public int BaseVersion { get; set; }

    [MaxLength(4000)]
    public string? Reason { get; set; }

    [MaxLength(4000)]
    public string? Findings { get; set; }

    [MaxLength(4000)]
    public string? TreatmentDone { get; set; }

    public bool NoCharge { get; set; }

    [MaxLength(50)]
    public List<NoteProcedureRequest> Procedures { get; set; } = [];
}

/// <summary>Closes the note the screen shows: <c>Version</c> must still be the saved one.</summary>
public sealed class CloseClinicalNoteRequest
{
    [Range(1, int.MaxValue)]
    public int Version { get; set; }
}

public sealed class AddAddendumRequest
{
    [Required(AllowEmptyStrings = false)]
    [MaxLength(2000)]
    public string Text { get; set; } = string.Empty;
}

public static class ClinicalErrorCodes
{
    /// <summary>The note is closed: only addenda now.</summary>
    public const string NoteClosed = "clinical_note_closed";

    /// <summary>Someone saved the note after this screen loaded it.</summary>
    public const string NoteOutdated = "clinical_note_outdated";

    /// <summary>Addenda need a closed note.</summary>
    public const string NoteNotClosed = "clinical_note_not_closed";

    /// <summary>Closing needs "Evolución / tratamiento realizado".</summary>
    public const string TreatmentRequired = "treatment_required";

    /// <summary>Closing needs at least one procedure or "no charge".</summary>
    public const string ProceduresRequired = "procedures_required";

    public const string NoChargeWithProcedures = "no_charge_with_procedures";

    /// <summary>Unknown or inactive procedure.</summary>
    public const string InvalidProcedure = "invalid_procedure";

    /// <summary>Not an FDI tooth number.</summary>
    public const string InvalidTooth = "invalid_tooth";

    /// <summary>The procedure is charged per tooth or surface: the line needs a tooth.</summary>
    public const string ToothRequired = "tooth_required";

    /// <summary>The procedure is charged per surface: the line needs its surfaces.</summary>
    public const string SurfacesRequired = "surfaces_required";

    /// <summary>Surfaces on a procedure that is not charged per surface, or letters other than M, O, D, V, L.</summary>
    public const string InvalidSurfaces = "invalid_surfaces";

    /// <summary>Per-tooth and per-surface lines are one tooth each (quantity 1).</summary>
    public const string InvalidQuantity = "invalid_quantity";

    /// <summary>Unknown catalog category or charge unit.</summary>
    public const string InvalidCategory = "invalid_procedure_category";

    public const string InvalidChargeUnit = "invalid_charge_unit";

    /// <summary>A branch price for a branch that is not the clinic's.</summary>
    public const string InvalidBranchPrice = "invalid_branch_price";

    /// <summary>The plan item is not a pending item of an approved plan of this patient, or is repeated.</summary>
    public const string InvalidPlanItem = "invalid_plan_item";

    /// <summary>On closing: a plan item of the note was done elsewhere or its plan was cancelled meanwhile.</summary>
    public const string PlanItemUnavailable = "plan_item_unavailable";

    /// <summary>Notes are written while the appointment is in treatment.</summary>
    public const string AppointmentNotInTreatment = "appointment_not_in_treatment";

    public const string ProcedureCodeTaken = "procedure_code_taken";

    public const string NoteNotFound = "clinical_note_not_found";
}
