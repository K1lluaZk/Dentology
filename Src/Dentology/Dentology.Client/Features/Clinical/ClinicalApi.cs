using Dentology.Client.Shared.Api;
using Dentology.Client.Shared.Auth;
using Dentology.Contracts.Dtos.Clinical;

namespace Dentology.Client.Features.Clinical;

public interface IClinicalApi
{
    /// <summary>The procedure catalog, by code. Inactive procedures only when asked (Configuración).</summary>
    Task<ApiResult<List<ProcedureDto>>> GetProceduresAsync(bool includeInactive = false, CancellationToken cancellationToken = default);

    Task<ApiResult<ProcedureDto>> CreateProcedureAsync(SaveProcedureRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<ProcedureDto>> UpdateProcedureAsync(Guid id, SaveProcedureRequest request, CancellationToken cancellationToken = default);

    /// <summary>The appointment's note, or an empty draft (Id null) while nothing was saved.</summary>
    Task<ApiResult<ClinicalNoteDto>> GetNoteAsync(Guid appointmentId, CancellationToken cancellationToken = default);

    Task<ApiResult<ClinicalNoteDto>> SaveNoteAsync(Guid appointmentId, SaveClinicalNoteRequest request, CancellationToken cancellationToken = default);

    /// <summary>Closes the note; the appointment goes to PendingPayment.</summary>
    Task<ApiResult<ClinicalNoteDto>> CloseNoteAsync(Guid appointmentId, CloseClinicalNoteRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<ClinicalNoteDto>> AddAddendumAsync(Guid appointmentId, AddAddendumRequest request, CancellationToken cancellationToken = default);

    /// <summary>Every note of the patient, newest first.</summary>
    Task<ApiResult<List<ClinicalNoteDto>>> GetPatientNotesAsync(Guid patientId, CancellationToken cancellationToken = default);
}

public sealed class ClinicalApi(HttpClient http, ISessionService session) : ApiClient(http, session), IClinicalApi
{
    public Task<ApiResult<List<ProcedureDto>>> GetProceduresAsync(bool includeInactive = false, CancellationToken cancellationToken = default)
        => GetAsync<List<ProcedureDto>>(includeInactive ? "api/procedures?includeInactive=true" : "api/procedures", cancellationToken);

    public Task<ApiResult<ProcedureDto>> CreateProcedureAsync(SaveProcedureRequest request, CancellationToken cancellationToken = default)
        => PostAsync<ProcedureDto>("api/procedures", request, cancellationToken);

    public Task<ApiResult<ProcedureDto>> UpdateProcedureAsync(Guid id, SaveProcedureRequest request, CancellationToken cancellationToken = default)
        => PutAsync<ProcedureDto>($"api/procedures/{id}", request, cancellationToken);

    public Task<ApiResult<ClinicalNoteDto>> GetNoteAsync(Guid appointmentId, CancellationToken cancellationToken = default)
        => GetAsync<ClinicalNoteDto>($"api/appointments/{appointmentId}/clinical-note", cancellationToken);

    public Task<ApiResult<ClinicalNoteDto>> SaveNoteAsync(Guid appointmentId, SaveClinicalNoteRequest request, CancellationToken cancellationToken = default)
        => PutAsync<ClinicalNoteDto>($"api/appointments/{appointmentId}/clinical-note", request, cancellationToken);

    public Task<ApiResult<ClinicalNoteDto>> CloseNoteAsync(Guid appointmentId, CloseClinicalNoteRequest request, CancellationToken cancellationToken = default)
        => PostAsync<ClinicalNoteDto>($"api/appointments/{appointmentId}/clinical-note/close", request, cancellationToken);

    public Task<ApiResult<ClinicalNoteDto>> AddAddendumAsync(Guid appointmentId, AddAddendumRequest request, CancellationToken cancellationToken = default)
        => PostAsync<ClinicalNoteDto>($"api/appointments/{appointmentId}/clinical-note/addenda", request, cancellationToken);

    public Task<ApiResult<List<ClinicalNoteDto>>> GetPatientNotesAsync(Guid patientId, CancellationToken cancellationToken = default)
        => GetAsync<List<ClinicalNoteDto>>($"api/patients/{patientId}/clinical-notes", cancellationToken);
}
