using Dentology.Application.Common;
using Dentology.Application.Scheduling;
using Dentology.Contracts.Dtos.Clinical;
using Dentology.Domain.Billing;
using Dentology.Domain.Clinical;
using Dentology.Domain.Core;
using Dentology.Domain.Patients;
using Dentology.Domain.Repository;
using Dentology.Domain.Scheduling;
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
    /// (straight on to Completed when the note is "no charge": there is nothing to collect).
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

        var lines = await LinesAsync(request.Procedures, appointment.BranchId, cancellationToken).ConfigureAwait(false);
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

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var history = note.Close(appointment, currentUser.RequireUserId(), now);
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
    /// Lines with the catalog's current code, name and the branch's price; unknown or inactive procedures are
    /// refused, and each line must follow its procedure's charge unit (tooth, surfaces, quantity).
    /// </summary>
    private async Task<IReadOnlyList<NoteProcedure>> LinesAsync(List<NoteProcedureRequest> requests, Guid branchId, CancellationToken cancellationToken)
    {
        if (requests.Count > ClinicalNote.MaxProcedures)
        {
            throw new BusinessRuleException(ClinicalErrorCodes.InvalidProcedure, $"A note has at most {ClinicalNote.MaxProcedures} procedures.");
        }

        var catalog = (await clinical.GetProceduresAsync(requests.Select(r => r.ProcedureId), cancellationToken).ConfigureAwait(false))
            .ToDictionary(p => p.Id);
        var lines = new List<NoteProcedure>(requests.Count);
        foreach (var request in requests)
        {
            if (!catalog.TryGetValue(request.ProcedureId, out var procedure) || !procedure.IsActive)
            {
                throw new BusinessRuleException(ClinicalErrorCodes.InvalidProcedure, $"Procedure {request.ProcedureId} is unknown or inactive.");
            }

            if (request.Tooth is { } tooth && !Tooth.IsValidFdi(tooth))
            {
                throw new BusinessRuleException(ClinicalErrorCodes.InvalidTooth, $"{tooth} is not an FDI tooth number.");
            }

            if (request.Quantity is < 1 or > NoteProcedure.MaxQuantity)
            {
                throw new BusinessRuleException(ClinicalErrorCodes.InvalidProcedure, $"Quantities go from 1 to {NoteProcedure.MaxQuantity}.");
            }

            var surfaces = Surfaces(procedure, request);
            if (procedure.ChargeUnit != ChargeUnit.General)
            {
                if (request.Tooth is null)
                {
                    throw new BusinessRuleException(ClinicalErrorCodes.ToothRequired, $"{procedure.Code} is charged per tooth: name the tooth.");
                }

                if (request.Quantity != 1)
                {
                    throw new BusinessRuleException(ClinicalErrorCodes.InvalidQuantity, $"{procedure.Code} is one line per tooth.");
                }
            }

            lines.Add(new NoteProcedure(procedure, branchId, request.Tooth, surfaces, request.Quantity));
        }

        return lines;
    }

    /// <summary>The surfaces a line names: required on per-surface procedures, refused on the others.</summary>
    private static ToothSurfaces Surfaces(Procedure procedure, NoteProcedureRequest request)
    {
        var given = !string.IsNullOrWhiteSpace(request.Surfaces);
        if (procedure.ChargeUnit != ChargeUnit.PerSurface)
        {
            return given
                ? throw new BusinessRuleException(ClinicalErrorCodes.InvalidSurfaces, $"{procedure.Code} is not charged per surface.")
                : ToothSurfaces.None;
        }

        if (!given)
        {
            throw new BusinessRuleException(ClinicalErrorCodes.SurfacesRequired, $"{procedure.Code} is charged per surface: mark the surfaces.");
        }

        return ToothSurfaceCodes.TryParse(request.Surfaces, out var surfaces)
            ? surfaces
            : throw new BusinessRuleException(ClinicalErrorCodes.InvalidSurfaces, $"'{request.Surfaces}' are not surfaces (M, O, D, V, L).");
    }

    private async Task<ClinicalNoteDto> ToDtoAsync(ClinicalNote? note, Appointment appointment, CancellationToken cancellationToken)
    {
        var branch = await lookup.BranchAsync(appointment.BranchId, cancellationToken).ConfigureAwait(false);
        var names = await users.GetNamesAsync(note.UserIds(appointment).Distinct(), cancellationToken).ConfigureAwait(false);
        return note.ToDto(appointment, BranchClock.For(branch), names, timeProvider.GetUtcNow().UtcDateTime);
    }
}
