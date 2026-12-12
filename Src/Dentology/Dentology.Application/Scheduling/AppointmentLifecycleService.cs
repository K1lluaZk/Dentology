using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Domain.Repository;
using Dentology.Domain.Scheduling;
using Dentology.Domain.StateMachines;
using Dentology.Infrastructure.Exceptions;

namespace Dentology.Application.Scheduling;

public interface IAppointmentLifecycleService
{
    Task<AppointmentDto> ConfirmAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The patient arrived (today's appointments only): starts the waiting-room timer.</summary>
    Task<AppointmentDto> CheckInAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The dentist takes the patient. Needs a dentist and a chair assigned.</summary>
    Task<AppointmentDto> StartTreatmentAsync(Guid id, CancellationToken cancellationToken = default);

    Task<AppointmentDto> MarkNoShowAsync(Guid id, NoShowRequest request, CancellationToken cancellationToken = default);

    Task<AppointmentDto> CancelAsync(Guid id, CancelAppointmentRequest request, CancellationToken cancellationToken = default);

    /// <summary>Every status change, oldest first, with who made it.</summary>
    Task<IReadOnlyList<AppointmentHistoryDto>> GetHistoryAsync(Guid id, CancellationToken cancellationToken = default);
}

/// <summary>
/// Status changes of an appointment through <see cref="AppointmentStateMachine"/> (work plan §9). Each one
/// stores an <see cref="AppointmentStatusHistory"/> row and tells the branch's screens.
/// </summary>
public sealed class AppointmentLifecycleService(
    ISchedulingRepository scheduling,
    IUserRepository users,
    ISchedulingLookup lookup,
    IUnitOfWork unitOfWork,
    IScheduleNotifier notifier,
    TimeProvider timeProvider) : IAppointmentLifecycleService
{
    public Task<AppointmentDto> ConfirmAsync(Guid id, CancellationToken cancellationToken = default)
        => ChangeAsync(id, AppointmentStatus.Confirmed, null, (appointment, now) => appointment.Confirm(now), cancellationToken);

    public Task<AppointmentDto> CheckInAsync(Guid id, CancellationToken cancellationToken = default)
        => ChangeAsync(
            id,
            AppointmentStatus.InWaitingRoom,
            (appointment, clock, now) =>
            {
                if (DateOnly.FromDateTime(clock.ToLocal(appointment.StartsAt)) != DateOnly.FromDateTime(clock.ToLocal(now)))
                {
                    throw new BusinessRuleException(SchedulingErrorCodes.NotToday, "Only today's appointments can be checked in.");
                }
            },
            (appointment, now) => appointment.CheckIn(now),
            cancellationToken);

    public Task<AppointmentDto> StartTreatmentAsync(Guid id, CancellationToken cancellationToken = default)
        => ChangeAsync(
            id,
            AppointmentStatus.InTreatment,
            (appointment, _, _) =>
            {
                if (appointment.DentistId is null || appointment.ChairId is null)
                {
                    throw new BusinessRuleException(SchedulingErrorCodes.AssignmentRequired, "Assign a dentist and a chair before starting.");
                }
            },
            (appointment, now) => appointment.StartTreatment(now),
            cancellationToken);

    public Task<AppointmentDto> MarkNoShowAsync(Guid id, NoShowRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeAsync(
            id,
            AppointmentStatus.NoShow,
            (appointment, _, now) =>
            {
                RequireReason(request.Reason);
                if (now < appointment.StartsAt)
                {
                    throw new BusinessRuleException(SchedulingErrorCodes.AppointmentNotStarted, "Wait until the appointment's time to mark a no-show.");
                }
            },
            (appointment, now) => appointment.MarkNoShow(request.Reason, now),
            cancellationToken);
    }

    public Task<AppointmentDto> CancelAsync(Guid id, CancelAppointmentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeAsync(
            id,
            AppointmentStatus.Cancelled,
            (_, _, _) => RequireReason(request.Reason),
            (appointment, now) => appointment.Cancel(request.Reason, now),
            cancellationToken);
    }

    public async Task<IReadOnlyList<AppointmentHistoryDto>> GetHistoryAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var appointment = await lookup.AppointmentAsync(id, cancellationToken).ConfigureAwait(false);
        var clock = BranchClock.For(await lookup.BranchAsync(appointment.BranchId, cancellationToken).ConfigureAwait(false));
        var history = await scheduling.GetStatusHistoryAsync(id, cancellationToken).ConfigureAwait(false);
        var names = await users.GetNamesAsync(
            history.Select(h => Guid.TryParse(h.CreatedBy, out var userId) ? userId : (Guid?)null).OfType<Guid>().Distinct(),
            cancellationToken).ConfigureAwait(false);
        return
        [
            .. history.Select(h => new AppointmentHistoryDto(
                h.FromStatus?.ToString(),
                h.ToStatus.ToString(),
                clock.ToLocal(h.ChangedAt),
                Guid.TryParse(h.CreatedBy, out var by) ? names.GetValueOrDefault(by) : null,
                h.Comment)),
        ];
    }

    private static void RequireReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new BusinessRuleException(SchedulingErrorCodes.ReasonRequired, "Say why.");
        }
    }

    /// <summary>
    /// Loads, checks the dentist's ownership, the state machine and <paramref name="precondition"/>, applies the
    /// change, stores its history row and notifies the branch.
    /// </summary>
    private async Task<AppointmentDto> ChangeAsync(
        Guid id,
        AppointmentStatus to,
        Action<Appointment, BranchClock, DateTime>? precondition,
        Func<Appointment, DateTime, AppointmentStatusHistory> change,
        CancellationToken cancellationToken)
    {
        var appointment = await lookup.AppointmentAsync(id, cancellationToken).ConfigureAwait(false);
        await lookup.EnsureMayActForAsync(appointment.DentistId, cancellationToken).ConfigureAwait(false);
        if (!AppointmentStateMachine.CanChange(appointment.Status, to))
        {
            var code = to == AppointmentStatus.Cancelled ? SchedulingErrorCodes.AppointmentNotPending : SchedulingErrorCodes.InvalidTransition;
            throw new ConflictException(code, $"An appointment cannot go from {appointment.Status} to {to}.");
        }

        var clock = BranchClock.For(await lookup.BranchAsync(appointment.BranchId, cancellationToken).ConfigureAwait(false));
        var now = timeProvider.GetUtcNow().UtcDateTime;
        precondition?.Invoke(appointment, clock, now);

        var history = change(appointment, now);
        await scheduling.AddStatusHistoryAsync(history, cancellationToken).ConfigureAwait(false);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        await notifier.BranchChangedAsync(
            appointment.BranchId,
            DateOnly.FromDateTime(clock.ToLocal(appointment.StartsAt)),
            appointment.Id,
            cancellationToken).ConfigureAwait(false);
        return await lookup.ToDtoAsync(appointment, cancellationToken).ConfigureAwait(false);
    }
}
