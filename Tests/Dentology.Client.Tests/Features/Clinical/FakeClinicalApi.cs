using System.Net;
using System.Text.Json;
using Dentology.Client.Features.Clinical;
using Dentology.Client.Shared.Api;
using Dentology.Contracts.Dtos.Clinical;

namespace Dentology.Client.Tests.Features.Clinical;

/// <summary>One clinical note held in memory, saved and closed like the API does; records every call.</summary>
internal sealed class FakeClinicalApi : IClinicalApi
{
    public static readonly Guid MainBranch = Guid.NewGuid();
    public static readonly Guid NorthBranch = Guid.NewGuid();

    public static readonly ProcedureDto Resin = Procedure("RES-01", "Restauración con resina", ProcedureCategories.Restorative, ChargeUnits.General, 3500m);
    public static readonly ProcedureDto Cleaning = Procedure("PRO-01", "Limpieza y profilaxis", ProcedureCategories.Preventive, ChargeUnits.General, 2500m);
    public static readonly ProcedureDto Retired = Procedure("OLD-01", "Procedimiento retirado", ProcedureCategories.Other, ChargeUnits.General, 100m) with { IsActive = false };

    /// <summary>Charged per surface; the north branch charges 2,000 instead of 1,800.</summary>
    public static readonly ProcedureDto Filling = Procedure("RES-02", "Resina por superficie", ProcedureCategories.Restorative, ChargeUnits.PerSurface, 1800m)
        with
    { BranchPrices = [new ProcedureBranchPriceDto(NorthBranch, 2000m)] };

    public static readonly ProcedureDto Extraction = Procedure("EXO-01", "Extracción simple", ProcedureCategories.OralSurgery, ChargeUnits.PerTooth, 2500m);

    public static ProcedureDto Procedure(string code, string name, string category, string unit, decimal price)
        => new(Guid.NewGuid(), code, name, category, unit, price, true, []);

    public List<ProcedureDto> Procedures { get; } = [Cleaning, Resin, Retired];

    /// <summary>Adds the per-surface and per-tooth procedures to the catalog.</summary>
    public FakeClinicalApi WithChargeUnits()
    {
        Procedures.AddRange([Filling, Extraction]);
        return this;
    }

    /// <summary>The note returned by GetNoteAsync (and changed by saves); null answers 404.</summary>
    public ClinicalNoteDto? Note { get; set; }

    public List<ClinicalNoteDto> PatientNotes { get; } = [];

    public List<SaveClinicalNoteRequest> Saves { get; } = [];

    public List<CloseClinicalNoteRequest> Closes { get; } = [];

    public List<AddAddendumRequest> Addenda { get; } = [];

    public List<(Guid? Id, SaveProcedureRequest Request)> SavedProcedures { get; } = [];

    /// <summary>Plan items the API copies into note lines (by item id), with their plan's number.</summary>
    public Dictionary<Guid, (string PlanNumber, Contracts.Dtos.Treatment.TreatmentPlanItemDto Item)> PlanItems { get; } = [];

    /// <summary>Answer for the next save, close or addendum, when set.</summary>
    public ApiError? Error { get; set; }

    /// <summary>An appointment at the north branch (prices of that branch).</summary>
    public static readonly Guid NorthAppointment = Guid.NewGuid();

    private static ProcedureDto ToDto(Guid id, SaveProcedureRequest request) => new(
        id,
        request.Code.Trim().ToUpperInvariant(),
        request.Name,
        request.Category,
        request.ChargeUnit,
        request.Price,
        request.IsActive,
        [.. request.BranchPrices.Select(b => new ProcedureBranchPriceDto(b.BranchId, b.Price))]);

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
            : ApiResult.Ok(ToDto(Guid.NewGuid(), request)));
    }

    public Task<ApiResult<ProcedureDto>> UpdateProcedureAsync(Guid id, SaveProcedureRequest request, CancellationToken cancellationToken = default)
    {
        SavedProcedures.Add((id, request));
        return Task.FromResult(Error is { } error
            ? ApiResult.Fail<ProcedureDto>(error)
            : ApiResult.Ok(ToDto(id, request)));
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
            if (r.PlanItemId is { } itemId)
            {
                var (number, item) = PlanItems[itemId];
                return new NoteProcedureDto(item.ProcedureId, item.Code, item.Name, item.Tooth, item.Surfaces, item.Quantity, item.UnitPrice, item.Amount)
                {
                    PlanItemId = item.Id,
                    PlanNumber = number,
                };
            }

            var procedure = Procedures.Single(p => p.Id == r.ProcedureId);
            var quantity = r.Surfaces is { Length: > 0 } surfaces ? surfaces.Length : r.Quantity;
            var price = procedure.PriceAt(Note!.AppointmentId == NorthAppointment ? NorthBranch : MainBranch);
            return new NoteProcedureDto(procedure.Id, procedure.Code, procedure.Name, r.Tooth, r.Surfaces, quantity, price, price * quantity);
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
