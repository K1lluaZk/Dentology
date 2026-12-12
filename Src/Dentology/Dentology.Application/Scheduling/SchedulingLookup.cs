using Dentology.Application.Common;
using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Domain.Core;
using Dentology.Domain.Identity;
using Dentology.Domain.Patients;
using Dentology.Domain.Repository;
using Dentology.Domain.Scheduling;
using Dentology.Infrastructure.Exceptions;

namespace Dentology.Application.Scheduling;

/// <summary>
/// Shared reads of the scheduling services: resolve the branch, dentist and chair a request names,
/// apply the "dentists only touch their own appointments" rule, and load what the DTOs show.
/// </summary>
public interface ISchedulingLookup
{
    Task<Branch> BranchAsync(Guid branchId, CancellationToken cancellationToken);

    /// <summary>An active user with the Dentist role, or 400 invalid_dentist.</summary>
    Task<User> DentistAsync(Guid dentistId, CancellationToken cancellationToken);

    /// <summary>An active chair of the branch, or 400 invalid_chair.</summary>
    Task<Chair?> ChairAsync(Guid? chairId, Guid branchId, CancellationToken cancellationToken);

    /// <summary>403 not_your_appointment when the signed-in user is a dentist acting for another dentist.</summary>
    Task EnsureMayActForAsync(Guid? dentistId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AppointmentDto>> ToDtosAsync(IReadOnlyList<Appointment> appointments, BranchClock clock, CancellationToken cancellationToken);

    Task<AppointmentDto> ToDtoAsync(Appointment appointment, CancellationToken cancellationToken);

    /// <summary>The appointment of the current clinic, or 404.</summary>
    Task<Appointment> AppointmentAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>409 with the clashing appointment or block when the slot breaks a <see cref="SchedulingRules"/> rule.</summary>
    Task EnsureFreeAsync(AppointmentSlot slot, BranchClock clock, CancellationToken cancellationToken);
}

public sealed class SchedulingLookup(
    IRepository<Branch> branches,
    IUserRepository users,
    IPatientRepository patients,
    IMedicalRecordRepository medicalRecords,
    ISchedulingRepository scheduling,
    ICurrentUserContext currentUser) : ISchedulingLookup
{
    public async Task<Branch> BranchAsync(Guid branchId, CancellationToken cancellationToken)
        => await branches.GetByIdAsync(branchId, cancellationToken).ConfigureAwait(false)
            ?? throw new BusinessRuleException(SchedulingErrorCodes.InvalidBranch, "The branch does not exist.");

    public async Task<User> DentistAsync(Guid dentistId, CancellationToken cancellationToken)
    {
        var dentist = await users.GetByIdAsync(dentistId, cancellationToken).ConfigureAwait(false);
        return dentist is { Role: UserRole.Dentist, IsActive: true }
            ? dentist
            : throw new BusinessRuleException(SchedulingErrorCodes.InvalidDentist, "Pick an active dentist of the clinic.");
    }

    public async Task<Chair?> ChairAsync(Guid? chairId, Guid branchId, CancellationToken cancellationToken)
    {
        if (chairId is not { } id)
        {
            return null;
        }

        var chair = await scheduling.GetChairAsync(id, cancellationToken).ConfigureAwait(false);
        return chair is { IsActive: true } && chair.BranchId == branchId
            ? chair
            : throw new BusinessRuleException(SchedulingErrorCodes.InvalidChair, "Pick an active chair of the branch.");
    }

    public async Task EnsureMayActForAsync(Guid? dentistId, CancellationToken cancellationToken)
    {
        var me = await users.GetByIdAsync(currentUser.RequireUserId(), cancellationToken).ConfigureAwait(false);
        if (me is { Role: UserRole.Dentist } && dentistId != me.Id)
        {
            throw new ForbiddenException(SchedulingErrorCodes.NotYourAppointment, "A dentist manages only their own appointments.");
        }
    }

    public async Task<AppointmentDto> ToDtoAsync(Appointment appointment, CancellationToken cancellationToken)
    {
        var branch = await BranchAsync(appointment.BranchId, cancellationToken).ConfigureAwait(false);
        var dtos = await ToDtosAsync([appointment], BranchClock.For(branch), cancellationToken).ConfigureAwait(false);
        return dtos[0];
    }

    public async Task<Appointment> AppointmentAsync(Guid id, CancellationToken cancellationToken)
        => await scheduling.GetAppointmentAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException("Appointment", id);

    public async Task EnsureFreeAsync(AppointmentSlot slot, BranchClock clock, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentNullException.ThrowIfNull(clock);
        var appointments = await scheduling
            .GetPossibleConflictsAsync(slot.BranchId, slot.DentistId, slot.PatientId, slot.StartsAt, slot.EndsAt, cancellationToken)
            .ConfigureAwait(false);
        var blocks = await scheduling.GetBlocksAsync(slot.BranchId, slot.StartsAt, slot.EndsAt, cancellationToken).ConfigureAwait(false);
        var schedules = slot.DentistId is { } dentistId
            ? await scheduling.GetSchedulesAsync([dentistId], cancellationToken).ConfigureAwait(false)
            : [];

        var check = SchedulingRules.Check(slot, appointments, blocks, schedules, clock.TimeZone);
        if (!check.IsOk)
        {
            throw new SchedulingConflictException(CodeOf(check.Conflict), check.WithId);
        }
    }

    internal static string CodeOf(SchedulingConflict conflict) => conflict switch
    {
        SchedulingConflict.Blocked => SchedulingErrorCodes.SlotBlocked,
        SchedulingConflict.OutsideWorkingHours => SchedulingErrorCodes.OutsideWorkingHours,
        SchedulingConflict.ChairBusy => SchedulingErrorCodes.ChairBusy,
        SchedulingConflict.DentistBusy => SchedulingErrorCodes.DentistBusy,
        SchedulingConflict.PatientBusy => SchedulingErrorCodes.PatientBusy,
        _ => throw new ArgumentOutOfRangeException(nameof(conflict), conflict, null),
    };

    public async Task<IReadOnlyList<AppointmentDto>> ToDtosAsync(
        IReadOnlyList<Appointment> appointments,
        BranchClock clock,
        CancellationToken cancellationToken)
    {
        var patientIds = appointments.Select(a => a.PatientId).Distinct().ToList();
        var found = await patients.GetManyAsync(patientIds, cancellationToken).ConfigureAwait(false);
        var alerts = await medicalRecords.CountActiveAlertsAsync(patientIds, cancellationToken).ConfigureAwait(false);
        var names = await users.GetNamesAsync(appointments.Select(a => a.DentistId).OfType<Guid>().Distinct(), cancellationToken).ConfigureAwait(false);
        var chairs = await scheduling.GetChairsAsync(null, cancellationToken).ConfigureAwait(false);
        var lookups = new AppointmentLookups(
            found.ToDictionary(p => p.Id),
            alerts,
            names,
            chairs.ToDictionary(c => c.Id));
        return [.. appointments.Select(a => a.ToDto(clock, lookups))];
    }
}
