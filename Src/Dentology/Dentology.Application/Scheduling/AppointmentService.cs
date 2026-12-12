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

    /// <summary>A patient without an appointment: booked from now and put straight in the waiting room.</summary>
    Task<AppointmentDto> WalkInAsync(WalkInRequest request, CancellationToken cancellationToken = default);

    /// <summary>New time, length, dentist or chair (drag and drop on the agenda).</summary>
    Task<AppointmentDto> RescheduleAsync(Guid id, RescheduleAppointmentRequest request, CancellationToken cancellationToken = default);

    /// <summary>Dentist and chair, same time. Until treatment starts (walk-ins in the waiting room).</summary>
    Task<AppointmentDto> AssignAsync(Guid id, AssignAppointmentRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// Books, moves and assigns appointments with no double booking (<see cref="SchedulingRules"/>).
/// Times in requests and DTOs are the branch's local time. Status changes: <see cref="AppointmentLifecycleService"/>.
/// </summary>
public sealed class AppointmentService(
    ISchedulingRepository scheduling,
    IPatientRepository patients,
    ISchedulingLookup lookup,
    IUnitOfWork unitOfWork,
    IScheduleNotifier notifier,
    TimeProvider timeProvider) : IAppointmentService
{
    public async Task<AppointmentDto> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var appointment = await lookup.AppointmentAsync(id, cancellationToken).ConfigureAwait(false);
        return await lookup.ToDtoAsync(appointment, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AppointmentDto> CreateAsync(CreateAppointmentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await lookup.EnsureMayActForAsync(request.DentistId, cancellationToken).ConfigureAwait(false);
        await EnsurePatientAsync(request.PatientId, cancellationToken).ConfigureAwait(false);
        var branch = await lookup.BranchAsync(request.BranchId, cancellationToken).ConfigureAwait(false);
        await lookup.DentistAsync(request.DentistId, cancellationToken).ConfigureAwait(false);
        var chair = await lookup.ChairAsync(request.ChairId, branch.Id, cancellationToken).ConfigureAwait(false);

        var clock = BranchClock.For(branch);
        var (start, end) = ValidTimes(clock, request.Start, request.DurationMinutes);
        await lookup.EnsureFreeAsync(
            new AppointmentSlot(null, request.PatientId, branch.Id, request.DentistId, chair?.Id, start, end),
            clock,
            cancellationToken).ConfigureAwait(false);

        var number = await scheduling.NextAppointmentNumberAsync(cancellationToken).ConfigureAwait(false);
        var appointment = new Appointment(number, request.PatientId, branch.Id, request.DentistId, chair?.Id, start, end, request.Reason);
        await scheduling.AddAppointmentAsync(appointment, cancellationToken).ConfigureAwait(false);
        await scheduling.AddStatusHistoryAsync(appointment.Booked(UtcNow()), cancellationToken).ConfigureAwait(false);
        return await SaveAsync(appointment, clock, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AppointmentDto> WalkInAsync(WalkInRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await lookup.EnsureMayActForAsync(request.DentistId, cancellationToken).ConfigureAwait(false);
        await EnsurePatientAsync(request.PatientId, cancellationToken).ConfigureAwait(false);
        var branch = await lookup.BranchAsync(request.BranchId, cancellationToken).ConfigureAwait(false);
        if (request.DentistId is { } dentistId)
        {
            await lookup.DentistAsync(dentistId, cancellationToken).ConfigureAwait(false);
        }

        var chair = await lookup.ChairAsync(request.ChairId, branch.Id, cancellationToken).ConfigureAwait(false);
        var clock = BranchClock.For(branch);
        var now = UtcNow();
        var localNow = clock.ToLocal(now);
        var localStart = localNow.Date.AddMinutes(Math.Floor(localNow.TimeOfDay.TotalMinutes / Appointment.MinuteStep) * Appointment.MinuteStep);
        var (start, end) = ValidTimes(clock, localStart, request.DurationMinutes);
        await lookup.EnsureFreeAsync(
            new AppointmentSlot(null, request.PatientId, branch.Id, request.DentistId, chair?.Id, start, end),
            clock,
            cancellationToken).ConfigureAwait(false);

        var number = await scheduling.NextAppointmentNumberAsync(cancellationToken).ConfigureAwait(false);
        var (appointment, history) = Appointment.WalkIn(number, request.PatientId, branch.Id, request.DentistId, chair?.Id, start, end, request.Reason, now);
        await scheduling.AddAppointmentAsync(appointment, cancellationToken).ConfigureAwait(false);
        await scheduling.AddStatusHistoryAsync(history, cancellationToken).ConfigureAwait(false);
        return await SaveAsync(appointment, clock, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AppointmentDto> RescheduleAsync(Guid id, RescheduleAppointmentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var appointment = await lookup.AppointmentAsync(id, cancellationToken).ConfigureAwait(false);
        await lookup.EnsureMayActForAsync(appointment.DentistId, cancellationToken).ConfigureAwait(false);
        await lookup.EnsureMayActForAsync(request.DentistId, cancellationToken).ConfigureAwait(false);
        if (!appointment.Status.IsPending())
        {
            throw new ConflictException(SchedulingErrorCodes.AppointmentNotPending, $"A {appointment.Status} appointment cannot be moved.");
        }

        var branch = await lookup.BranchAsync(appointment.BranchId, cancellationToken).ConfigureAwait(false);
        await lookup.DentistAsync(request.DentistId, cancellationToken).ConfigureAwait(false);
        var chair = await lookup.ChairAsync(request.ChairId, branch.Id, cancellationToken).ConfigureAwait(false);
        var clock = BranchClock.For(branch);
        var oldDate = DateOnly.FromDateTime(clock.ToLocal(appointment.StartsAt));
        var (start, end) = ValidTimes(clock, request.Start, request.DurationMinutes);
        await lookup.EnsureFreeAsync(
            new AppointmentSlot(appointment.Id, appointment.PatientId, branch.Id, request.DentistId, chair?.Id, start, end),
            clock,
            cancellationToken).ConfigureAwait(false);

        appointment.Move(request.DentistId, chair?.Id, start, end);
        var dto = await SaveAsync(appointment, clock, cancellationToken).ConfigureAwait(false);
        if (oldDate != DateOnly.FromDateTime(dto.Start))
        {
            await notifier.BranchChangedAsync(branch.Id, oldDate, appointment.Id, cancellationToken).ConfigureAwait(false);
        }

        return dto;
    }

    public async Task<AppointmentDto> AssignAsync(Guid id, AssignAppointmentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var appointment = await lookup.AppointmentAsync(id, cancellationToken).ConfigureAwait(false);
        if (appointment.DentistId is not null)
        {
            await lookup.EnsureMayActForAsync(appointment.DentistId, cancellationToken).ConfigureAwait(false);
        }

        await lookup.EnsureMayActForAsync(request.DentistId, cancellationToken).ConfigureAwait(false);
        if (!appointment.Status.CanBeAssigned())
        {
            throw new ConflictException(SchedulingErrorCodes.InvalidTransition, $"A {appointment.Status} appointment cannot change dentist or chair.");
        }

        var branch = await lookup.BranchAsync(appointment.BranchId, cancellationToken).ConfigureAwait(false);
        if (request.DentistId is { } dentistId)
        {
            await lookup.DentistAsync(dentistId, cancellationToken).ConfigureAwait(false);
        }

        var chair = await lookup.ChairAsync(request.ChairId, branch.Id, cancellationToken).ConfigureAwait(false);
        var clock = BranchClock.For(branch);
        await lookup.EnsureFreeAsync(
            new AppointmentSlot(appointment.Id, appointment.PatientId, branch.Id, request.DentistId, chair?.Id, appointment.StartsAt, appointment.EndsAt),
            clock,
            cancellationToken).ConfigureAwait(false);

        appointment.Assign(request.DentistId, chair?.Id);
        return await SaveAsync(appointment, clock, cancellationToken).ConfigureAwait(false);
    }

    private DateTime UtcNow() => timeProvider.GetUtcNow().UtcDateTime;

    private async Task EnsurePatientAsync(Guid patientId, CancellationToken cancellationToken)
    {
        _ = await patients.GetByIdAsync(patientId, cancellationToken).ConfigureAwait(false)
            ?? throw new BusinessRuleException(SchedulingErrorCodes.InvalidPatient, "The patient does not exist.");
    }

    private async Task<AppointmentDto> SaveAsync(Appointment appointment, BranchClock clock, CancellationToken cancellationToken)
    {
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        var date = DateOnly.FromDateTime(clock.ToLocal(appointment.StartsAt));
        await notifier.BranchChangedAsync(appointment.BranchId, date, appointment.Id, cancellationToken).ConfigureAwait(false);
        return await lookup.ToDtoAsync(appointment, cancellationToken).ConfigureAwait(false);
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
}
