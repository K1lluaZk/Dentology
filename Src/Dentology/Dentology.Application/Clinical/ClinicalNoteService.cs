using Dentology.Application.Common;
using Dentology.Application.Scheduling;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Domain.Billing;
using Dentology.Domain.Clinical;
using Dentology.Domain.Core;
using Dentology.Domain.Patients;
using Dentology.Domain.Repository;
using Dentology.Domain.Scheduling;
using Dentology.Domain.Treatment;
using Dentology.Infrastructure.Exceptions;

namespace Dentology.Application.Clinical;

public interface IClinicalNoteService
{
    /// <summary>The appointment's note; an empty draft while it is in treatment and nothing was saved; else 404.</summary>
    Task<ClinicalNoteDto> GetAsync(Guid appointmentId, CancellationToken cancellationToken = default);

    /// <summary>Saves the draft (creating it on the first save). Only the appointment's dentist.</summary>
    Task<ClinicalNoteDto> SaveDraftAsync(Guid appointmentId, SaveClinicalNoteRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Closes the note: it is frozen, its procedures become charges and the appointment goes to PendingPayment
    /// (straight on to Completed when the note is "no charge": there is nothing to collect). Plan items done in the
    /// visit are marked done, which recalculates their plans' progress.
    /// </summary>
    Task<ClinicalNoteDto> CloseAsync(Guid appointmentId, CloseClinicalNoteRequest request, CancellationToken cancellationToken = default);

    Task<ClinicalNoteDto> AddAddendumAsync(Guid appointmentId, AddAddendumRequest request, CancellationToken cancellationToken = default);

    /// <summary>The patient's notes, newest first (the clinical evolution).</summary>
    Task<IReadOnlyList<ClinicalNoteDto>> GetPatientNotesAsync(Guid patientId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Clinical note per appointment (work plan §9.2): written while the appointment is in treatment,
/// closed by its dentist (InTreatment → PendingPayment), then corrected only with addenda.
/// </summary>
public sealed class ClinicalNoteService(
    IClinicalRepository clinical,
    ITreatmentPlanRepository plans,
    IBillingRepository billing,
    ISchedulingRepository scheduling,
    IPatientRepository patients,
    IUserRepository users,
    ISchedulingLookup lookup,
    IUnitOfWork unitOfWork,
    IScheduleNotifier notifier,
    ICurrentUserContext currentUser,
    TimeProvider timeProvider) : IClinicalNoteService
{
    public async Task<ClinicalNoteDto> GetAsync(Guid appointmentId, CancellationToken cancellationToken = default)
    {
        var appointment = await lookup.AppointmentAsync(appointmentId, cancellationToken).ConfigureAwait(false);
        var note = await clinical.GetNoteByAppointmentAsync(appointmentId, cancellationToken).ConfigureAwait(false);
        if (note is null && (appointment.Status != AppointmentStatus.InTreatment || appointment.DentistId is null))
        {
            throw new NotFoundException(nameof(ClinicalNote), appointmentId);
        }

        return await ToDtoAsync(note, appointment, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ClinicalNoteDto> SaveDraftAsync(Guid appointmentId, SaveClinicalNoteRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var appointment = await lookup.AppointmentAsync(appointmentId, cancellationToken).ConfigureAwait(false);
        await lookup.EnsureMayActForAsync(appointment.DentistId, cancellationToken).ConfigureAwait(false);
        var note = await clinical.GetNoteByAppointmentAsync(appointmentId, cancellationToken).ConfigureAwait(false);
        EnsureEditable(note, appointment, request.BaseVersion);
        if (request.NoCharge && request.Procedures.Count > 0)
        {
            throw new BusinessRuleException(ClinicalErrorCodes.NoChargeWithProcedures, "A no-charge note has no procedures.");
        }

        var lines = await LinesAsync(request.Procedures, appointment, cancellationToken).ConfigureAwait(false);
        if (note is null)
        {
            note = ClinicalNote.Start(appointment);
            await clinical.AddNoteAsync(note, cancellationToken).ConfigureAwait(false);
        }

        note.SaveDraft(new ClinicalNoteContent(request.Reason, request.Findings, request.TreatmentDone), lines, request.NoCharge);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(note, appointment, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ClinicalNoteDto> CloseAsync(Guid appointmentId, CloseClinicalNoteRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var appointment = await lookup.AppointmentAsync(appointmentId, cancellationToken).ConfigureAwait(false);
        await lookup.EnsureMayActForAsync(appointment.DentistId, cancellationToken).ConfigureAwait(false);
        var note = await clinical.GetNoteByAppointmentAsync(appointmentId, cancellationToken).ConfigureAwait(false)
            ?? throw new BusinessRuleException(ClinicalErrorCodes.TreatmentRequired, "Save the note before closing it.");
        EnsureEditable(note, appointment, request.Version);
        if (note.TreatmentDone is null)
        {
            throw new BusinessRuleException(ClinicalErrorCodes.TreatmentRequired, "Write what was done before closing the note.");
        }

        if (note.Procedures.Count == 0 && !note.NoCharge)
        {
            throw new BusinessRuleException(ClinicalErrorCodes.ProceduresRequired, "Add at least one procedure or mark \"no charge\".");
        }

        var done = await PlanItemsDoneAsync(note, appointment, cancellationToken).ConfigureAwait(false);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var history = note.Close(appointment, currentUser.RequireUserId(), now);
        foreach (var (plan, itemIds) in done)
        {
            plan.CompleteItems(itemIds, appointment.Id, now);
        }

        await scheduling.AddStatusHistoryAsync(history, cancellationToken).ConfigureAwait(false);
        await billing.AddChargesAsync(Charge.ForClosedNote(note, appointment), cancellationToken).ConfigureAwait(false);
        if (note.NoCharge)
        {
            await scheduling.AddStatusHistoryAsync(appointment.Complete(now), cancellationToken).ConfigureAwait(false);
        }

        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);

        var dto = await ToDtoAsync(note, appointment, cancellationToken).ConfigureAwait(false);
        await notifier.BranchChangedAsync(appointment.BranchId, DateOnly.FromDateTime(dto.AppointmentStart), appointment.Id, cancellationToken)
            .ConfigureAwait(false);
        return dto;
    }

    public async Task<ClinicalNoteDto> AddAddendumAsync(Guid appointmentId, AddAddendumRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var appointment = await lookup.AppointmentAsync(appointmentId, cancellationToken).ConfigureAwait(false);
        await lookup.EnsureMayActForAsync(appointment.DentistId, cancellationToken).ConfigureAwait(false);
        var note = await clinical.GetNoteByAppointmentAsync(appointmentId, cancellationToken).ConfigureAwait(false);
        if (note is not { IsClosed: true })
        {
            throw new ConflictException(ClinicalErrorCodes.NoteNotClosed, "Addenda are added once the note is closed; edit the draft instead.");
        }

        var addendum = note.AddAddendum(request.Text, timeProvider.GetUtcNow().UtcDateTime);
        await clinical.AddAddendumAsync(addendum, cancellationToken).ConfigureAwait(false);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(note, appointment, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ClinicalNoteDto>> GetPatientNotesAsync(Guid patientId, CancellationToken cancellationToken = default)
    {
        if (await patients.GetByIdAsync(patientId, cancellationToken).ConfigureAwait(false) is null)
        {
            throw new NotFoundException(nameof(Patient), patientId);
        }

        var notes = await clinical.GetNotesByPatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var result = new List<ClinicalNoteDto>(notes.Count);
        foreach (var note in notes)
        {
            var appointment = await lookup.AppointmentAsync(note.AppointmentId, cancellationToken).ConfigureAwait(false);
            result.Add(await ToDtoAsync(note, appointment, cancellationToken).ConfigureAwait(false));
        }

        return result;
    }

    /// <summary>A draft of an appointment in treatment, at the version the screen loaded.</summary>
    private static void EnsureEditable(ClinicalNote? note, Appointment appointment, int baseVersion)
    {
        if (note is { IsClosed: true })
        {
            throw new ConflictException(ClinicalErrorCodes.NoteClosed, "The note is closed: add an addendum instead.");
        }

        if (appointment.Status != AppointmentStatus.InTreatment || appointment.DentistId is null)
        {
            throw new ConflictException(ClinicalErrorCodes.AppointmentNotInTreatment, "Clinical notes are written while the appointment is in treatment.");
        }

        if ((note?.Version ?? 0) != baseVersion)
        {
            throw new ConflictException(
                ClinicalErrorCodes.NoteOutdated,
                $"The note is at version {note?.Version ?? 0}; the screen loaded version {baseVersion}.");
        }
    }

    /// <summary>
    /// The note's lines in the order given: catalog lines priced at the appointment's branch, and plan lines copied
    /// from a pending item of one of the patient's approved plans (at the approved price).
    /// </summary>
    private async Task<IReadOnlyList<NoteProcedure>> LinesAsync(List<NoteProcedureRequest> requests, Appointment appointment, CancellationToken cancellationToken)
    {
        if (requests.Count > ClinicalNote.MaxProcedures)
        {
            throw new BusinessRuleException(ClinicalErrorCodes.InvalidProcedure, $"A note has at most {ClinicalNote.MaxProcedures} procedures.");
        }

        var catalog = requests.Where(r => r.PlanItemId is null).ToList();
        var catalogLines = await ProcedureLines.BuildAsync(
            clinical,
            [.. catalog.Select(r => new ProcedureLines.Request(r.ProcedureId, r.Tooth, r.Surfaces, r.Quantity))],
            appointment.BranchId,
            cancellationToken).ConfigureAwait(false);

        var planItemIds = requests.Where(r => r.PlanItemId is not null).Select(r => r.PlanItemId!.Value).ToList();
        if (planItemIds.Count != planItemIds.Distinct().Count())
        {
            throw new BusinessRuleException(ClinicalErrorCodes.InvalidPlanItem, "A plan item is done once per note.");
        }

        var active = planItemIds.Count == 0
            ? []
            : await ActivePlansAsync(appointment.PatientId, cancellationToken).ConfigureAwait(false);
        var lines = new List<NoteProcedure>(requests.Count);
        var nextCatalogLine = 0;
        foreach (var request in requests)
        {
            if (request.PlanItemId is not { } itemId)
            {
                lines.Add(catalogLines[nextCatalogLine++]);
                continue;
            }

            var plan = PendingPlanOf(active, itemId)
                ?? throw new BusinessRuleException(ClinicalErrorCodes.InvalidPlanItem, "The item is not pending in an approved plan of this patient.");
            lines.Add(NoteProcedure.FromPlanItem(plan, itemId));
        }

        return lines;
    }

    /// <summary>The plans whose items the note does, checked again on closing (a plan may change meanwhile).</summary>
    private async Task<List<(TreatmentPlan Plan, List<Guid> ItemIds)>> PlanItemsDoneAsync(
        ClinicalNote note,
        Appointment appointment,
        CancellationToken cancellationToken)
    {
        var itemIds = note.Procedures.Where(p => p.PlanItemId is not null).Select(p => p.PlanItemId!.Value).ToList();
        if (itemIds.Count == 0)
        {
            return [];
        }

        var active = await ActivePlansAsync(appointment.PatientId, cancellationToken).ConfigureAwait(false);
        var done = new List<(TreatmentPlan Plan, List<Guid> ItemIds)>();
        foreach (var itemId in itemIds)
        {
            var plan = PendingPlanOf(active, itemId)
                ?? throw new ConflictException(
                    ClinicalErrorCodes.PlanItemUnavailable,
                    "A plan item of the note was done in another visit or its plan was cancelled: remove it and add the procedure again.");
            var entry = done.FindIndex(d => d.Plan.Id == plan.Id);
            if (entry < 0)
            {
                done.Add((plan, [itemId]));
            }
            else
            {
                done[entry].ItemIds.Add(itemId);
            }
        }

        return done;
    }

    private async Task<List<TreatmentPlan>> ActivePlansAsync(Guid patientId, CancellationToken cancellationToken)
        => [.. (await plans.GetByPatientAsync(patientId, cancellationToken).ConfigureAwait(false)).Where(p => p.IsActive)];

    private static TreatmentPlan? PendingPlanOf(List<TreatmentPlan> active, Guid itemId)
        => active.FirstOrDefault(p => p.Items.Any(i => i.Id == itemId && i.Status == PlanItemStatus.Approved));

    private async Task<ClinicalNoteDto> ToDtoAsync(ClinicalNote? note, Appointment appointment, CancellationToken cancellationToken)
    {
        var branch = await lookup.BranchAsync(appointment.BranchId, cancellationToken).ConfigureAwait(false);
        var names = await users.GetNamesAsync(note.UserIds(appointment).Distinct(), cancellationToken).ConfigureAwait(false);
        return note.ToDto(appointment, BranchClock.For(branch), names, timeProvider.GetUtcNow().UtcDateTime);
    }
}
