using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Domain.Patients;
using Dentology.Domain.Repository;
using Dentology.Domain.Scheduling;
using Dentology.Infrastructure.Exceptions;

namespace Dentology.Application.Scheduling;

public interface IAppointmentService
{
    Task<AppointmentDto> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<AppointmentDto> CreateAsync(CreateAppointmentRequest request, CancellationToken cancellationToken = default);

    /// <summary>New time, length, dentist or chair (drag and drop on the agenda).</summary>
    Task<AppointmentDto> RescheduleAsync(Guid id, RescheduleAppointmentRequest request, CancellationToken cancellationToken = default);

    Task<AppointmentDto> CancelAsync(Guid id, CancelAppointmentRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// Books, moves and cancels appointments with no double booking (<see cref="SchedulingRules"/>).
/// Times in requests and DTOs are the branch's local time.
/// </summary>
public sealed class AppointmentService(
    ISchedulingRepository scheduling,
    IPatientRepository patients,
    ISchedulingLookup lookup,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IAppointmentService
{
    public async Task<AppointmentDto> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var appointment = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(appointment, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AppointmentDto> CreateAsync(CreateAppointmentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await lookup.EnsureMayActForAsync(request.DentistId, cancellationToken).ConfigureAwait(false);
        _ = await patients.GetByIdAsync(request.PatientId, cancellationToken).ConfigureAwait(false)
            ?? throw new BusinessRuleException(SchedulingErrorCodes.InvalidPatient, "The patient does not exist.");
        var branch = await lookup.BranchAsync(request.BranchId, cancellationToken).ConfigureAwait(false);
        await lookup.DentistAsync(request.DentistId, cancellationToken).ConfigureAwait(false);
        var chair = await lookup.ChairAsync(request.ChairId, branch.Id, cancellationToken).ConfigureAwait(false);

        var clock = BranchClock.For(branch);
        var (start, end) = ValidTimes(clock, request.Start, request.DurationMinutes);
        await EnsureFreeAsync(
            new AppointmentSlot(null, request.PatientId, branch.Id, request.DentistId, chair?.Id, start, end),
            clock,
            cancellationToken).ConfigureAwait(false);

        var number = await scheduling.NextAppointmentNumberAsync(cancellationToken).ConfigureAwait(false);
        var appointment = new Appointment(number, request.PatientId, branch.Id, request.DentistId, chair?.Id, start, end, request.Reason);
        await scheduling.AddAppointmentAsync(appointment, cancellationToken).ConfigureAwait(false);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(appointment, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AppointmentDto> RescheduleAsync(Guid id, RescheduleAppointmentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var appointment = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        await lookup.EnsureMayActForAsync(appointment.DentistId, cancellationToken).ConfigureAwait(false);
        await lookup.EnsureMayActForAsync(request.DentistId, cancellationToken).ConfigureAwait(false);
        EnsurePending(appointment);

        var branch = await lookup.BranchAsync(appointment.BranchId, cancellationToken).ConfigureAwait(false);
        await lookup.DentistAsync(request.DentistId, cancellationToken).ConfigureAwait(false);
        var chair = await lookup.ChairAsync(request.ChairId, branch.Id, cancellationToken).ConfigureAwait(false);
        var clock = BranchClock.For(branch);
        var (start, end) = ValidTimes(clock, request.Start, request.DurationMinutes);
        await EnsureFreeAsync(
            new AppointmentSlot(appointment.Id, appointment.PatientId, branch.Id, request.DentistId, chair?.Id, start, end),
            clock,
            cancellationToken).ConfigureAwait(false);

        appointment.Move(request.DentistId, chair?.Id, start, end);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(appointment, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AppointmentDto> CancelAsync(Guid id, CancelAppointmentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var appointment = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        await lookup.EnsureMayActForAsync(appointment.DentistId, cancellationToken).ConfigureAwait(false);
        EnsurePending(appointment);
        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new BusinessRuleException(SchedulingErrorCodes.ReasonRequired, "Say why the appointment is cancelled.");
        }

        appointment.Cancel(request.Reason, timeProvider.GetUtcNow().UtcDateTime);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(appointment, cancellationToken).ConfigureAwait(false);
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

    private static void EnsurePending(Appointment appointment)
    {
        if (!appointment.Status.IsPending())
        {
            throw new ConflictException(
                SchedulingErrorCodes.AppointmentNotPending,
                $"A {appointment.Status} appointment cannot be moved or cancelled.");
        }
    }

    /// <summary>On the 5-minute grid, inside one local day, not on a past day.</summary>
    private (DateTime Start, DateTime End) ValidTimes(BranchClock clock, DateTime localStart, int durationMinutes)
    {
        var localEnd = localStart.AddMinutes(durationMinutes);
        if (durationMinutes is < Appointment.MinuteStep or > 480
            || durationMinutes % Appointment.MinuteStep != 0
            || localStart.Second != 0 || localStart.Millisecond != 0 || localStart.Minute % Appointment.MinuteStep != 0
            || localEnd.Date != localStart.Date && localEnd.TimeOfDay != TimeSpan.Zero
            || DateOnly.FromDateTime(localStart) < clock.Today(timeProvider))
        {
            throw new BusinessRuleException(
                SchedulingErrorCodes.InvalidTime,
                "Appointments start on a 5-minute step, last 5 minutes to 8 hours, stay within one day and are not in the past.");
        }

        return (clock.ToUtc(localStart), clock.ToUtc(localEnd));
    }

    private async Task EnsureFreeAsync(AppointmentSlot slot, BranchClock clock, CancellationToken cancellationToken)
    {
        var appointments = await scheduling
            .GetPossibleConflictsAsync(slot.BranchId, slot.DentistId, slot.PatientId, slot.StartsAt, slot.EndsAt, cancellationToken)
            .ConfigureAwait(false);
        var blocks = await scheduling.GetBlocksAsync(slot.BranchId, slot.StartsAt, slot.EndsAt, cancellationToken).ConfigureAwait(false);
        var schedules = await scheduling.GetSchedulesAsync([slot.DentistId], cancellationToken).ConfigureAwait(false);

        var check = SchedulingRules.Check(slot, appointments, blocks, schedules, clock.TimeZone);
        if (!check.IsOk)
        {
            throw new SchedulingConflictException(CodeOf(check.Conflict), check.WithId);
        }
    }

    private async Task<Appointment> FindAsync(Guid id, CancellationToken cancellationToken)
        => await scheduling.GetAppointmentAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException("Appointment", id);

    private async Task<AppointmentDto> ToDtoAsync(Appointment appointment, CancellationToken cancellationToken)
    {
        var branch = await lookup.BranchAsync(appointment.BranchId, cancellationToken).ConfigureAwait(false);
        var dtos = await lookup.ToDtosAsync([appointment], BranchClock.For(branch), cancellationToken).ConfigureAwait(false);
        return dtos[0];
    }
}
