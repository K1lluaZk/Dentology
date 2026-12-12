using System.Net;
using System.Text.Json;
using Dentology.Client.Features.Clinical;
using Dentology.Client.Shared.Api;
using Dentology.Contracts.Dtos.Clinical;

namespace Dentology.Client.Tests.Features.Clinical;

/// <summary>One clinical note held in memory, saved and closed like the API does; records every call.</summary>
internal sealed class FakeClinicalApi : IClinicalApi
{
    public static readonly ProcedureDto Resin = new(Guid.NewGuid(), "RES-01", "Restauración con resina", 3500m, true);
    public static readonly ProcedureDto Cleaning = new(Guid.NewGuid(), "PRO-01", "Limpieza y profilaxis", 2500m, true);
    public static readonly ProcedureDto Retired = new(Guid.NewGuid(), "OLD-01", "Procedimiento retirado", 100m, false);

    public List<ProcedureDto> Procedures { get; } = [Cleaning, Resin, Retired];

    /// <summary>The note returned by GetNoteAsync (and changed by saves); null answers 404.</summary>
    public ClinicalNoteDto? Note { get; set; }

    public List<ClinicalNoteDto> PatientNotes { get; } = [];

    public List<SaveClinicalNoteRequest> Saves { get; } = [];

    public List<CloseClinicalNoteRequest> Closes { get; } = [];

    public List<AddAddendumRequest> Addenda { get; } = [];

    public List<(Guid? Id, SaveProcedureRequest Request)> SavedProcedures { get; } = [];

    /// <summary>Answer for the next save, close or addendum, when set.</summary>
    public ApiError? Error { get; set; }

    public static ApiError Problem(HttpStatusCode status, string code) => new(status, code, new Dictionary<string, JsonElement>());

    public static ClinicalNoteDto EmptyDraft(Guid appointmentId, Guid patientId, Guid dentistId, DateTime now) => new(
        null, appointmentId, "CT-0001", now.Date.AddHours(9), patientId, dentistId, "Dra. Ana Gómez", "Draft",
        null, null, null, false, [], 0m, 0, null, null, null, [], now);

    public Task<ApiResult<List<ProcedureDto>>> GetProceduresAsync(bool includeInactive = false, CancellationToken cancellationToken = default)
        => Task.FromResult(ApiResult.Ok(Procedures.Where(p => includeInactive || p.IsActive).OrderBy(p => p.Code, StringComparer.Ordinal).ToList()));

    public Task<ApiResult<ProcedureDto>> CreateProcedureAsync(SaveProcedureRequest request, CancellationToken cancellationToken = default)
    {
        SavedProcedures.Add((null, request));
        return Task.FromResult(Error is { } error
            ? ApiResult.Fail<ProcedureDto>(error)
            : ApiResult.Ok(new ProcedureDto(Guid.NewGuid(), request.Code.Trim().ToUpperInvariant(), request.Name, request.Price, request.IsActive)));
    }

    public Task<ApiResult<ProcedureDto>> UpdateProcedureAsync(Guid id, SaveProcedureRequest request, CancellationToken cancellationToken = default)
    {
        SavedProcedures.Add((id, request));
        return Task.FromResult(Error is { } error
            ? ApiResult.Fail<ProcedureDto>(error)
            : ApiResult.Ok(new ProcedureDto(id, request.Code.Trim().ToUpperInvariant(), request.Name, request.Price, request.IsActive)));
    }

    public Task<ApiResult<ClinicalNoteDto>> GetNoteAsync(Guid appointmentId, CancellationToken cancellationToken = default)
        => Task.FromResult(Note is { } note ? ApiResult.Ok(note) : ApiResult.Fail<ClinicalNoteDto>(Problem(HttpStatusCode.NotFound, "not_found")));

    public Task<ApiResult<ClinicalNoteDto>> SaveNoteAsync(Guid appointmentId, SaveClinicalNoteRequest request, CancellationToken cancellationToken = default)
    {
        Saves.Add(request);
        if (Error is { } error)
        {
            return Task.FromResult(ApiResult.Fail<ClinicalNoteDto>(error));
        }

        var lines = request.Procedures.Select(r =>
        {
            var procedure = Procedures.Single(p => p.Id == r.ProcedureId);
            return new NoteProcedureDto(procedure.Id, procedure.Code, procedure.Name, r.Tooth, r.Quantity, procedure.Price, procedure.Price * r.Quantity);
        }).ToList();
        Note = Note! with
        {
            Id = Note.Id ?? Guid.NewGuid(),
            Reason = request.Reason,
            Findings = request.Findings,
            TreatmentDone = request.TreatmentDone,
            NoCharge = request.NoCharge,
            Procedures = lines,
            Total = lines.Sum(l => l.Amount),
            Version = Note.Version + 1,
            SavedAt = Note.Now,
        };
        return Task.FromResult(ApiResult.Ok(Note));
    }

    public Task<ApiResult<ClinicalNoteDto>> CloseNoteAsync(Guid appointmentId, CloseClinicalNoteRequest request, CancellationToken cancellationToken = default)
    {
        Closes.Add(request);
        if (Error is { } error)
        {
            return Task.FromResult(ApiResult.Fail<ClinicalNoteDto>(error));
        }

        Note = Note! with { Status = "Closed", ClosedAt = Note.Now, ClosedBy = Note.DentistName, Version = Note.Version + 1 };
        return Task.FromResult(ApiResult.Ok(Note));
    }

    public Task<ApiResult<ClinicalNoteDto>> AddAddendumAsync(Guid appointmentId, AddAddendumRequest request, CancellationToken cancellationToken = default)
    {
        Addenda.Add(request);
        if (Error is { } error)
        {
            return Task.FromResult(ApiResult.Fail<ClinicalNoteDto>(error));
        }

        Note = Note! with { Addenda = [.. Note.Addenda, new ClinicalNoteAddendumDto(Guid.NewGuid(), request.Text, Note.Now, Note.DentistName)] };
        return Task.FromResult(ApiResult.Ok(Note));
    }

    public Task<ApiResult<List<ClinicalNoteDto>>> GetPatientNotesAsync(Guid patientId, CancellationToken cancellationToken = default)
        => Task.FromResult(ApiResult.Ok(PatientNotes.ToList()));
}
