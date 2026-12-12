namespace Dentology.Application.Scheduling;

/// <summary>
/// Tells every agenda and waiting-room screen of the branch that a day changed (work plan §9.3:
/// "every status change is broadcast to all screens in the branch"). The API implements it with SignalR.
/// </summary>
public interface IScheduleNotifier
{
    Task BranchChangedAsync(Guid branchId, DateOnly date, Guid? appointmentId, CancellationToken cancellationToken = default);
}
