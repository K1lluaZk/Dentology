using Dentology.Application.Clinical;
using Dentology.Contracts.Auth;
using Dentology.Contracts.Dtos.Clinical;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Controllers;

/// <summary>
/// Clinical note per appointment. Clinical roles read (Admin, Dentist, Assistant); only the appointment's
/// dentist writes, closes (→ PendingPayment) and adds addenda.
/// </summary>
[ApiController]
public sealed class ClinicalNotesController(IClinicalNoteService notes) : ControllerBase
{
    /// <summary>The note, or an empty draft (no id, version 0) while the appointment is in treatment.</summary>
    [HttpGet("api/appointments/{appointmentId:guid}/clinical-note")]
    [Authorize(Policy = Permissions.ClinicalRecordsView)]
    public Task<ClinicalNoteDto> Get(Guid appointmentId, CancellationToken cancellationToken)
        => notes.GetAsync(appointmentId, cancellationToken);

    /// <summary>Saves the draft. 409 <c>clinical_note_outdated</c> if it was saved after <c>baseVersion</c>.</summary>
    [HttpPut("api/appointments/{appointmentId:guid}/clinical-note")]
    [Authorize(Policy = Permissions.ClinicalRecordsEdit)]
    public Task<ClinicalNoteDto> Save(Guid appointmentId, SaveClinicalNoteRequest request, CancellationToken cancellationToken)
        => notes.SaveDraftAsync(appointmentId, request, cancellationToken);

    /// <summary>Closes the note; the appointment moves to PendingPayment.</summary>
    [HttpPost("api/appointments/{appointmentId:guid}/clinical-note/close")]
    [Authorize(Policy = Permissions.ClinicalRecordsEdit)]
    public Task<ClinicalNoteDto> Close(Guid appointmentId, CloseClinicalNoteRequest request, CancellationToken cancellationToken)
        => notes.CloseAsync(appointmentId, request, cancellationToken);

    [HttpPost("api/appointments/{appointmentId:guid}/clinical-note/addenda")]
    [Authorize(Policy = Permissions.ClinicalRecordsEdit)]
    public Task<ClinicalNoteDto> AddAddendum(Guid appointmentId, AddAddendumRequest request, CancellationToken cancellationToken)
        => notes.AddAddendumAsync(appointmentId, request, cancellationToken);

    /// <summary>The patient's notes, newest first.</summary>
    [HttpGet("api/patients/{patientId:guid}/clinical-notes")]
    [Authorize(Policy = Permissions.ClinicalRecordsView)]
    public Task<IReadOnlyList<ClinicalNoteDto>> GetPatientNotes(Guid patientId, CancellationToken cancellationToken)
        => notes.GetPatientNotesAsync(patientId, cancellationToken);
}
