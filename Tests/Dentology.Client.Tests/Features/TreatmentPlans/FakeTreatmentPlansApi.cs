using Dentology.Client.Features.TreatmentPlans;
using Dentology.Client.Shared.Api;
using Dentology.Client.Tests.Features.Clinical;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Contracts.Dtos.Treatment;

namespace Dentology.Client.Tests.Features.TreatmentPlans;

/// <summary>Plans held in memory, priced from a catalog and decided like the API does; records every call.</summary>
internal sealed class FakeTreatmentPlansApi(IReadOnlyList<ProcedureDto> catalog) : ITreatmentPlansApi
{
    public static readonly Guid PatientId = Guid.Parse("7a1d3f00-0000-4000-8000-000000000002");
    public static readonly Guid Branch = Guid.Parse("7a1d3f00-0000-4000-8000-000000000003");

    public Dictionary<Guid, TreatmentPlanDto> Plans { get; } = [];

    public List<SaveTreatmentPlanRequest> Saves { get; } = [];

    public List<ApproveTreatmentPlanRequest> Approvals { get; } = [];

    public List<RejectTreatmentPlanRequest> Rejections { get; } = [];

    public List<CancelTreatmentPlanRequest> Cancels { get; } = [];

    public List<Guid> Quotes { get; } = [];

    /// <summary>Answer for the next write, when set.</summary>
    public ApiError? Error { get; set; }

    public bool ListFails { get; set; }

    public TreatmentPlanDto Seed(SaveTreatmentPlanRequest request, string status = TreatmentPlanStatuses.Draft)
    {
        var plan = Build(Guid.NewGuid(), Plans.Count + 1, 1, request) with { Status = status };
        Plans[plan.Id] = plan;
        return plan;
    }

    public Task<ApiResult<List<TreatmentPlanSummaryDto>>> GetByPatientAsync(Guid patientId, CancellationToken cancellationToken = default)
        => Task.FromResult(ListFails
            ? ApiResult.Fail<List<TreatmentPlanSummaryDto>>(ApiError.Network)
            : ApiResult.Ok(Plans.Values.OrderByDescending(p => p.Number, StringComparer.Ordinal)
                .Select(p => new TreatmentPlanSummaryDto(p.Id, p.Number, p.Title, p.Status, p.CreatedAt, p.DentistName, p.Items.Count, p.Total, p.ApprovedTotal)
                {
                    AcceptedCount = p.AcceptedCount,
                    DoneCount = p.DoneCount,
                    Progress = p.Progress,
                })
                .ToList()));

    public Task<ApiResult<List<TreatmentPlanDto>>> GetActiveAsync(Guid patientId, CancellationToken cancellationToken = default)
        => Task.FromResult(ApiResult.Ok(Plans.Values
            .Where(p => TreatmentPlanStatuses.IsActive(p.Status))
            .OrderBy(p => p.Number, StringComparer.Ordinal)
            .ToList()));

    /// <summary>Records the patient's approval of these items, as the API does.</summary>
    public TreatmentPlanDto Approve(Guid planId, IEnumerable<Guid> itemIds)
    {
        var approved = ApproveAsync(planId, new ApproveTreatmentPlanRequest { Version = Plans[planId].Version, ItemIds = [.. itemIds] });
        return approved.GetAwaiter().GetResult().Value!;
    }

    /// <summary>Marks items done as a closed note would, recalculating progress.</summary>
    public TreatmentPlanDto MarkDone(Guid planId, params Guid[] itemIds)
    {
        var old = Plans[planId];
        var items = old.Items.Select(i => itemIds.Contains(i.Id)
            ? i with { Status = PlanItemStatuses.Done, DoneAt = new DateTime(2026, 12, 20, 15, 0, 0, DateTimeKind.Utc), DoneInAppointmentId = Guid.NewGuid() }
            : i).ToList();
        var accepted = items.Count(i => i.Status is PlanItemStatuses.Approved or PlanItemStatuses.Done);
        var done = items.Where(i => i.Status == PlanItemStatuses.Done).ToList();
        var plan = old with
        {
            Items = items,
            Status = items.Any(i => i.Status == PlanItemStatuses.Approved) ? old.Status : TreatmentPlanStatuses.Completed,
            AcceptedCount = accepted,
            DoneCount = done.Count,
            DoneTotal = done.Sum(i => i.Amount),
            Progress = accepted == 0 ? 0 : done.Count * 100 / accepted,
            CompletedAt = items.Any(i => i.Status == PlanItemStatuses.Approved) ? null : new DateTime(2026, 12, 20, 15, 0, 0, DateTimeKind.Utc),
        };
        Plans[planId] = plan;
        return plan;
    }

    public Task<ApiResult<TreatmentPlanDto>> GetAsync(Guid planId, CancellationToken cancellationToken = default)
        => Task.FromResult(Plans.TryGetValue(planId, out var plan)
            ? ApiResult.Ok(plan)
            : ApiResult.Fail<TreatmentPlanDto>(FakeClinicalApi.Problem(System.Net.HttpStatusCode.NotFound, "not_found")));

    public Task<ApiResult<TreatmentPlanDto>> CreateAsync(Guid patientId, SaveTreatmentPlanRequest request, CancellationToken cancellationToken = default)
    {
        Saves.Add(request);
        if (Fail<TreatmentPlanDto>() is { } failed)
        {
            return failed;
        }

        var plan = Build(Guid.NewGuid(), Plans.Count + 1, 1, request);
        Plans[plan.Id] = plan;
        return Task.FromResult(ApiResult.Ok(plan));
    }

    public Task<ApiResult<TreatmentPlanDto>> SaveAsync(Guid planId, SaveTreatmentPlanRequest request, CancellationToken cancellationToken = default)
    {
        Saves.Add(request);
        if (Fail<TreatmentPlanDto>() is { } failed)
        {
            return failed;
        }

        var old = Plans[planId];
        var plan = Build(planId, int.Parse(old.Number[3..], System.Globalization.CultureInfo.InvariantCulture), old.Version + 1, request);
        Plans[planId] = plan;
        return Task.FromResult(ApiResult.Ok(plan));
    }

    public Task<ApiResult<TreatmentPlanDto>> ApproveAsync(Guid planId, ApproveTreatmentPlanRequest request, CancellationToken cancellationToken = default)
    {
        Approvals.Add(request);
        if (Fail<TreatmentPlanDto>() is { } failed)
        {
            return failed;
        }

        var old = Plans[planId];
        var items = old.Items.Select(i => i with { Status = request.ItemIds.Contains(i.Id) ? PlanItemStatuses.Approved : PlanItemStatuses.Declined }).ToList();
        var all = items.All(i => i.Status == PlanItemStatuses.Approved);
        return Decide(old with
        {
            Items = items,
            Status = all ? TreatmentPlanStatuses.Approved : TreatmentPlanStatuses.PartiallyApproved,
            ApprovedTotal = items.Where(i => i.Status == PlanItemStatuses.Approved).Sum(i => i.Amount),
            AcceptedCount = items.Count(i => i.Status == PlanItemStatuses.Approved),
            DecidedAt = new DateTime(2026, 12, 13, 15, 0, 0, DateTimeKind.Utc),
            DecidedBy = "Laura Recepción",
            DecisionNote = request.Note,
        });
    }

    public Task<ApiResult<TreatmentPlanDto>> RejectAsync(Guid planId, RejectTreatmentPlanRequest request, CancellationToken cancellationToken = default)
    {
        Rejections.Add(request);
        if (Fail<TreatmentPlanDto>() is { } failed)
        {
            return failed;
        }

        var old = Plans[planId];
        return Decide(old with
        {
            Status = TreatmentPlanStatuses.Rejected,
            Items = [.. old.Items.Select(i => i with { Status = PlanItemStatuses.Declined })],
            DecidedAt = new DateTime(2026, 12, 13, 15, 0, 0, DateTimeKind.Utc),
            DecidedBy = "Laura Recepción",
            DecisionNote = request.Note,
        });
    }

    public Task<ApiResult<TreatmentPlanDto>> CancelAsync(Guid planId, CancelTreatmentPlanRequest request, CancellationToken cancellationToken = default)
    {
        Cancels.Add(request);
        if (Fail<TreatmentPlanDto>() is { } failed)
        {
            return failed;
        }

        return Decide(Plans[planId] with
        {
            Status = TreatmentPlanStatuses.Cancelled,
            CancelledAt = new DateTime(2026, 12, 13, 15, 0, 0, DateTimeKind.Utc),
            DecisionNote = request.Reason,
        });
    }

    public Task<ApiResult<byte[]>> GetQuoteAsync(Guid planId, CancellationToken cancellationToken = default)
    {
        Quotes.Add(planId);
        return Task.FromResult(ApiResult.Ok(new byte[] { 0x25, 0x50, 0x44, 0x46 }));
    }

    private Task<ApiResult<TreatmentPlanDto>> Decide(TreatmentPlanDto plan)
    {
        plan = plan with { Version = plan.Version + 1 };
        Plans[plan.Id] = plan;
        return Task.FromResult(ApiResult.Ok(plan));
    }

    private Task<ApiResult<T>>? Fail<T>()
    {
        if (Error is not { } error)
        {
            return null;
        }

        Error = null;
        return Task.FromResult(ApiResult.Fail<T>(error));
    }

    private TreatmentPlanDto Build(Guid id, int number, int version, SaveTreatmentPlanRequest request)
    {
        var branch = request.BranchId ?? Branch;
        var items = request.Phases
            .SelectMany((phase, index) => phase.Items.Select(item => (Phase: index + 1, Item: item)))
            .Select(f =>
            {
                var procedure = catalog.Single(p => p.Id == f.Item.ProcedureId);
                var units = f.Item.Surfaces?.Length ?? f.Item.Quantity;
                var price = procedure.PriceAt(branch);
                return new TreatmentPlanItemDto(
                    Guid.NewGuid(), f.Phase, procedure.Id, procedure.Code, procedure.Name, f.Item.Tooth, f.Item.Surfaces, units, price, price * units, f.Item.Note, PlanItemStatuses.Proposed);
            })
            .ToList();
        return new TreatmentPlanDto(
            id,
            PatientId,
            $"PT-{number:00000}",
            request.Title,
            TreatmentPlanStatuses.Draft,
            version,
            branch,
            "Sede principal",
            Guid.NewGuid(),
            "Dra. Ana Gómez",
            new DateTime(2026, 12, 13, 14, 0, 0, DateTimeKind.Utc),
            [.. request.Phases.Select((p, i) => new TreatmentPhaseDto(i + 1, p.Name))],
            items,
            items.Sum(i => i.Amount),
            0m,
            null,
            null,
            null,
            null);
    }
}
