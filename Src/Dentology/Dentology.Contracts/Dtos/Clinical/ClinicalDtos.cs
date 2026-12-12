using System.ComponentModel.DataAnnotations;

namespace Dentology.Contracts.Dtos.Clinical;

/// <summary>A procedure of the clinic's catalog. Price in DOP.</summary>
public sealed record ProcedureDto(Guid Id, string Code, string Name, decimal Price, bool IsActive);

public sealed class SaveProcedureRequest
{
    [Required(AllowEmptyStrings = false)]
    [MaxLength(20)]
    public string Code { get; set; } = string.Empty;

    [Required(AllowEmptyStrings = false)]
    [MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    [Range(typeof(decimal), "0", "10000000")]
    public decimal Price { get; set; }

    public bool IsActive { get; set; } = true;
}

/// <summary>A procedure line of a note: catalog code, name and price as they were when saved.</summary>
public sealed record NoteProcedureDto(Guid ProcedureId, string Code, string Name, int? Tooth, int Quantity, decimal UnitPrice, decimal Amount);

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

    [Range(1, 32)]
    public int Quantity { get; set; } = 1;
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

    /// <summary>Notes are written while the appointment is in treatment.</summary>
    public const string AppointmentNotInTreatment = "appointment_not_in_treatment";

    public const string ProcedureCodeTaken = "procedure_code_taken";

    public const string NoteNotFound = "clinical_note_not_found";
}
