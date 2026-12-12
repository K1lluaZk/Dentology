namespace Dentology.Domain.Clinical;

/// <summary>Procedure catalog and clinical notes of the current clinic.</summary>
public interface IClinicalRepository
{
    /// <summary>By code; inactive ones only when asked.</summary>
    Task<IReadOnlyList<Procedure>> GetProceduresAsync(bool includeInactive, CancellationToken cancellationToken = default);

    Task<Procedure?> GetProcedureAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Procedure>> GetProceduresAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);

    /// <summary>Whether another procedure of the clinic already uses the code.</summary>
    Task<bool> ProcedureCodeExistsAsync(string code, Guid? exceptId, CancellationToken cancellationToken = default);

    Task AddProcedureAsync(Procedure procedure, CancellationToken cancellationToken = default);

    /// <summary>The appointment's note with its addenda, or null.</summary>
    Task<ClinicalNote?> GetNoteByAppointmentAsync(Guid appointmentId, CancellationToken cancellationToken = default);

    /// <summary>The patient's notes with their addenda, newest first.</summary>
    Task<IReadOnlyList<ClinicalNote>> GetNotesByPatientAsync(Guid patientId, CancellationToken cancellationToken = default);

    Task AddNoteAsync(ClinicalNote note, CancellationToken cancellationToken = default);

    Task AddAddendumAsync(ClinicalNoteAddendum addendum, CancellationToken cancellationToken = default);
}
