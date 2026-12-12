using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Infrastructure.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Dentology.API.Hubs;

/// <summary>
/// Real-time agenda (work plan §9.3). A screen joins its branch and gets <see cref="ScheduleChangedMessage"/>
/// whenever an appointment or block of that branch changes. Groups are named after the clinic in the
/// user's token, so joining another clinic's branch id only joins an empty group.
/// </summary>
[Authorize]
public sealed class ScheduleHub : Hub
{
    private const string GroupKey = "group";

    public static string GroupName(Guid clinicId, Guid branchId) => $"{clinicId:N}:{branchId:N}";

    /// <summary>Joins the branch's group and leaves the one joined before.</summary>
    public async Task JoinBranch(Guid branchId)
    {
        if (!Guid.TryParse(Context.User?.FindFirst(DentologyClaims.ClinicId)?.Value, out var clinicId))
        {
            throw new HubException("No clinic in the access token.");
        }

        if (Context.Items.TryGetValue(GroupKey, out var previous) && previous is string old)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, old);
        }

        var group = GroupName(clinicId, branchId);
        await Groups.AddToGroupAsync(Context.ConnectionId, group);
        Context.Items[GroupKey] = group;
    }
}

/// <summary>Sends <see cref="ScheduleHubContract.ScheduleChanged"/> to the branch's screens of the current clinic.</summary>
public sealed class SignalRScheduleNotifier(IHubContext<ScheduleHub> hub, Domain.Core.ICurrentUserContext currentUser)
    : Application.Scheduling.IScheduleNotifier
{
    public Task BranchChangedAsync(Guid branchId, DateOnly date, Guid? appointmentId, CancellationToken cancellationToken = default)
        => currentUser.ClinicId is { } clinicId
            ? hub.Clients.Group(ScheduleHub.GroupName(clinicId, branchId))
                .SendAsync(ScheduleHubContract.ScheduleChanged, new ScheduleChangedMessage(branchId, date, appointmentId), cancellationToken)
            : Task.CompletedTask;
}
