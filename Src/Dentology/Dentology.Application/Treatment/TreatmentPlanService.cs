using Dentology.Application.Clinical;
using Dentology.Application.Common;
using Dentology.Application.Scheduling;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Contracts.Dtos.Treatment;
using Dentology.Domain.Clinical;
using Dentology.Domain.Core;
using Dentology.Domain.Identity;
using Dentology.Domain.Patients;
using Dentology.Domain.Repository;
using Dentology.Domain.Treatment;
using Dentology.Infrastructure.Exceptions;
using Dentology.Infrastructure.Pdf;

namespace Dentology.Application.Treatment;

public interface ITreatmentPlanService
{
    /// <summary>The patient's plans, newest first.</summary>
    Task<IReadOnlyList<TreatmentPlanSummaryDto>> GetByPatientAsync(Guid patientId, CancellationToken cancellationToken = default);

    Task<TreatmentPlanDto> GetAsync(Guid planId, CancellationToken cancellationToken = default);

    /// <summary>The patient's approved plans with items still to do, oldest first (what a visit can carry out).</summary>
    Task<IReadOnlyList<TreatmentPlanDto>> GetActiveByPatientAsync(Guid patientId, CancellationToken cancellationToken = default);

    /// <summary>A new draft by the signed-in dentist.</summary>
    Task<TreatmentPlanDto> CreateAsync(Guid patientId, SaveTreatmentPlanRequest request, CancellationToken cancellationToken = default);

    /// <summary>Replaces the draft's phases and items, re-priced at the plan's branch.</summary>
    Task<TreatmentPlanDto> SaveAsync(Guid planId, SaveTreatmentPlanRequest request, CancellationToken cancellationToken = default);

    Task<TreatmentPlanDto> ApproveAsync(Guid planId, ApproveTreatmentPlanRequest request, CancellationToken cancellationToken = default);

    Task<TreatmentPlanDto> RejectAsync(Guid planId, RejectTreatmentPlanRequest request, CancellationToken cancellationToken = default);

    Task<TreatmentPlanDto> CancelAsync(Guid planId, CancelTreatmentPlanRequest request, CancellationToken cancellationToken = default);

    /// <summary>The plan's quote as a PDF, with its file name.</summary>
    Task<(byte[] Pdf, string FileName)> QuoteAsync(Guid planId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Treatment plans (work plan §10): built by a dentist from the odontogram's findings, grouped in phases and
/// priced at a branch; the patient approves the quote whole or in part. A decided plan never changes.
/// </summary>
public sealed class TreatmentPlanService(
    ITreatmentPlanRepository plans,
    IClinicalRepository clinical,
    IPatientRepository patients,
    IRepository<Branch> branches,
    IClinicRepository clinics,
    IUserRepository users,
    IQuoteRenderer renderer,
    IUnitOfWork unitOfWork,
    ICurrentUserContext currentUser,
    TimeProvider timeProvider) : ITreatmentPlanService
{
    public async Task<IReadOnlyList<TreatmentPlanSummaryDto>> GetByPatientAsync(Guid patientId, CancellationToken cancellationToken = default)
    {
        await PatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var list = await plans.GetByPatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var names = await users.GetNamesAsync(list.Select(p => p.DentistId).Distinct(), cancellationToken).ConfigureAwait(false);
        return
        [
            .. list.Select(p => new TreatmentPlanSummaryDto(
                p.Id,
                TreatmentPlan.FormatNumber(p.Number),
                p.Title,
                p.Status.ToString(),
                Utc(p.CreatedAt),
                names.GetValueOrDefault(p.DentistId) ?? "—",
                p.Items.Count,
                p.Total,
                p.ApprovedTotal)
            {
                AcceptedCount = p.AcceptedCount,
                DoneCount = p.DoneCount,
                Progress = p.Progress,
            }),
        ];
    }

    public async Task<IReadOnlyList<TreatmentPlanDto>> GetActiveByPatientAsync(Guid patientId, CancellationToken cancellationToken = default)
    {
        await PatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var list = await plans.GetByPatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var result = new List<TreatmentPlanDto>();
        foreach (var plan in list.Where(p => p.IsActive).OrderBy(p => p.Number))
        {
            result.Add(await ToDtoAsync(plan, cancellationToken).ConfigureAwait(false));
        }

        return result;
    }

    public async Task<TreatmentPlanDto> GetAsync(Guid planId, CancellationToken cancellationToken = default)
        => await ToDtoAsync(await PlanAsync(planId, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    public async Task<TreatmentPlanDto> CreateAsync(Guid patientId, SaveTreatmentPlanRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await PatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var branch = await BranchAsync(request.BranchId, null, cancellationToken).ConfigureAwait(false);
        var (phases, items) = await ContentAsync(request, branch.Id, cancellationToken).ConfigureAwait(false);
        var number = await plans.NextNumberAsync(cancellationToken).ConfigureAwait(false);
        var plan = new TreatmentPlan(patientId, number, currentUser.RequireUserId());
        plan.Revise(branch.Id, request.Title, phases, items);
        await plans.AddAsync(plan, cancellationToken).ConfigureAwait(false);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(plan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<TreatmentPlanDto> SaveAsync(Guid planId, SaveTreatmentPlanRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var plan = await PlanAsync(planId, cancellationToken).ConfigureAwait(false);
        EnsureDraft(plan, request.BaseVersion);
        var branch = await BranchAsync(request.BranchId, plan.BranchId, cancellationToken).ConfigureAwait(false);
        var (phases, items) = await ContentAsync(request, branch.Id, cancellationToken).ConfigureAwait(false);
        plan.Revise(branch.Id, request.Title, phases, items);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(plan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<TreatmentPlanDto> ApproveAsync(Guid planId, ApproveTreatmentPlanRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var plan = await PlanAsync(planId, cancellationToken).ConfigureAwait(false);
        EnsureDraft(plan, request.Version);
        if (plan.Items.Count == 0)
        {
            throw new BusinessRuleException(TreatmentPlanErrorCodes.Empty, "Add items to the plan before it is approved.");
        }

        var ids = request.ItemIds.ToHashSet();
        if (ids.Count == 0 || ids.Any(id => plan.Items.All(i => i.Id != id)))
        {
            throw new BusinessRuleException(TreatmentPlanErrorCodes.InvalidItems, "Approve at least one of the plan's items.");
        }

        plan.Approve(ids, currentUser.RequireUserId(), request.Note, Now);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(plan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<TreatmentPlanDto> RejectAsync(Guid planId, RejectTreatmentPlanRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var plan = await PlanAsync(planId, cancellationToken).ConfigureAwait(false);
        EnsureDraft(plan, request.Version);
        plan.Reject(currentUser.RequireUserId(), request.Note, Now);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(plan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<TreatmentPlanDto> CancelAsync(Guid planId, CancelTreatmentPlanRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var plan = await PlanAsync(planId, cancellationToken).ConfigureAwait(false);
        if (!plan.IsOpen)
        {
            throw new ConflictException(TreatmentPlanErrorCodes.Closed, $"The plan is {plan.Status}: it is final.");
        }

        EnsureVersion(plan, request.Version);
        plan.Cancel(request.Reason, Now);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(plan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<(byte[] Pdf, string FileName)> QuoteAsync(Guid planId, CancellationToken cancellationToken = default)
    {
        var plan = await PlanAsync(planId, cancellationToken).ConfigureAwait(false);
        var dto = await ToDtoAsync(plan, cancellationToken).ConfigureAwait(false);
        var patient = await PatientAsync(plan.PatientId, cancellationToken).ConfigureAwait(false);
        var clinic = await clinics.GetByIdAsync(patient.ClinicId, cancellationToken).ConfigureAwait(false);
        var branch = await branches.GetByIdAsync(plan.BranchId, cancellationToken).ConfigureAwait(false);
        var clock = branch is null ? BranchClock.For(new Branch("—")) : BranchClock.For(branch);
        var pdf = renderer.Render(new QuotePdfModel(
            clinic?.Name ?? string.Empty,
            clinic?.TaxId,
            dto.BranchName,
            patient.FullName,
            Patient.FormatRecordNumber(patient.RecordNumber),
            dto.Number,
            dto.Title,
            dto.Status,
            dto.DentistName,
            clock.ToLocal(plan.CreatedAt),
            plan.CancelledAt is { } cancelled ? clock.ToLocal(cancelled) : plan.DecidedAt is { } decided ? clock.ToLocal(decided) : null,
            dto.DecisionNote,
            [
                .. dto.Phases.Select(phase => new QuotePdfPhase(
                    phase.Number,
                    phase.Name,
                    [.. dto.Items.Where(i => i.Phase == phase.Number).Select(i => new QuotePdfLine(
                        i.Code, i.Name, i.Tooth, i.Surfaces, i.Quantity, i.UnitPrice, i.Amount, i.Status, i.Note))])),
            ],
            dto.Total,
            dto.ApprovedTotal,
            clock.ToLocal(Now)));
        return (pdf, $"presupuesto-{dto.Number}.pdf");
    }

    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    /// <summary>Phases and priced items of a request; each problem has its own error code.</summary>
    private async Task<(List<TreatmentPhase> Phases, List<TreatmentPlanItem> Items)> ContentAsync(
        SaveTreatmentPlanRequest request,
        Guid branchId,
        CancellationToken cancellationToken)
    {
        if (request.Phases.Count is 0 or > TreatmentPlan.MaxPhases
            || request.Phases.Sum(p => p.Items.Count) > TreatmentPlan.MaxItems
            || request.Phases.Any(p => p.Name?.Trim().Length > TreatmentPhase.NameMaxLength))
        {
            throw new BusinessRuleException(
                TreatmentPlanErrorCodes.InvalidPhases,
                $"A plan has 1 to {TreatmentPlan.MaxPhases} phases and at most {TreatmentPlan.MaxItems} items.");
        }

        var flat = request.Phases
            .SelectMany((phase, index) => phase.Items.Select(item => (Phase: index + 1, Item: item)))
            .ToList();
        var lines = await ProcedureLines.BuildAsync(
            clinical,
            [.. flat.Select(f => new ProcedureLines.Request(f.Item.ProcedureId, f.Item.Tooth, f.Item.Surfaces, f.Item.Quantity))],
            branchId,
            cancellationToken).ConfigureAwait(false);
        var phases = request.Phases.Select((phase, index) => new TreatmentPhase(index + 1, phase.Name)).ToList();
        var items = flat.Select((f, index) => new TreatmentPlanItem(f.Phase, lines[index], f.Item.Note)).ToList();
        return (phases, items);
    }

    /// <summary>The branch asked for (it must be the clinic's), else the plan's, else the clinic's first.</summary>
    private async Task<Branch> BranchAsync(Guid? requested, Guid? current, CancellationToken cancellationToken)
    {
        if (requested is { } id)
        {
            return await branches.GetByIdAsync(id, cancellationToken).ConfigureAwait(false)
                ?? throw new BusinessRuleException(TreatmentPlanErrorCodes.InvalidBranch, "The branch is not one of the clinic's.");
        }

        var all = await branches.GetAllAsync(cancellationToken).ConfigureAwait(false);
        return all.FirstOrDefault(b => b.Id == current)
            ?? all.OrderBy(b => b.CreatedAt).FirstOrDefault()
            ?? throw new BusinessRuleException(TreatmentPlanErrorCodes.InvalidBranch, "The clinic has no branch to price the plan.");
    }

    private static void EnsureDraft(TreatmentPlan plan, int version)
    {
        if (!plan.IsOpen)
        {
            throw new ConflictException(TreatmentPlanErrorCodes.Closed, $"The plan is {plan.Status}: it is final.");
        }

        if (!plan.IsDraft)
        {
            throw new ConflictException(TreatmentPlanErrorCodes.NotDraft, $"The plan is {plan.Status}: only drafts change.");
        }

        EnsureVersion(plan, version);
    }

    private static void EnsureVersion(TreatmentPlan plan, int version)
    {
        if (plan.Version != version)
        {
            throw new ConflictException(
                TreatmentPlanErrorCodes.Outdated,
                $"The plan is at version {plan.Version}; the screen loaded version {version}.");
        }
    }

    private async Task<TreatmentPlan> PlanAsync(Guid planId, CancellationToken cancellationToken)
        => await plans.GetAsync(planId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(nameof(TreatmentPlan), planId);

    private async Task<Patient> PatientAsync(Guid patientId, CancellationToken cancellationToken)
        => await patients.GetByIdAsync(patientId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(nameof(Patient), patientId);

    private async Task<TreatmentPlanDto> ToDtoAsync(TreatmentPlan plan, CancellationToken cancellationToken)
    {
        var branch = await branches.GetByIdAsync(plan.BranchId, cancellationToken).ConfigureAwait(false);
        var people = new List<Guid> { plan.DentistId };
        if (plan.DecidedBy is { } decidedBy)
        {
            people.Add(decidedBy);
        }

        var names = await users.GetNamesAsync(people.Distinct(), cancellationToken).ConfigureAwait(false);
        return new TreatmentPlanDto(
            plan.Id,
            plan.PatientId,
            TreatmentPlan.FormatNumber(plan.Number),
            plan.Title,
            plan.Status.ToString(),
            plan.Version,
            plan.BranchId,
            branch?.Name ?? "—",
            plan.DentistId,
            names.GetValueOrDefault(plan.DentistId) ?? "—",
            Utc(plan.CreatedAt),
            [.. plan.Phases.OrderBy(p => p.Number).Select(p => new TreatmentPhaseDto(p.Number, p.Name))],
            [
                .. plan.Items.OrderBy(i => i.Position).Select(i => new TreatmentPlanItemDto(
                    i.Id,
                    i.Phase,
                    i.ProcedureId,
                    i.Code,
                    i.Name,
                    i.Tooth,
                    ToothSurfaceCodes.FormatOrNull(i.Surfaces),
                    i.Quantity,
                    i.UnitPrice,
                    i.Amount,
                    i.Note,
                    i.Status.ToString())
                {
                    DoneAt = i.DoneAt is { } doneAt ? Utc(doneAt) : null,
                    DoneInAppointmentId = i.DoneInAppointmentId,
                }),
            ],
            plan.Total,
            plan.ApprovedTotal,
            plan.DecidedAt is { } at ? Utc(at) : null,
            plan.DecidedBy is { } by ? names.GetValueOrDefault(by) : null,
            plan.DecisionNote,
            plan.CancelledAt is { } cancelledAt ? Utc(cancelledAt) : null)
        {
            AcceptedCount = plan.AcceptedCount,
            DoneCount = plan.DoneCount,
            DoneTotal = plan.DoneTotal,
            Progress = plan.Progress,
            CompletedAt = plan.CompletedAt is { } completedAt ? Utc(completedAt) : null,
        };
    }

    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
}
