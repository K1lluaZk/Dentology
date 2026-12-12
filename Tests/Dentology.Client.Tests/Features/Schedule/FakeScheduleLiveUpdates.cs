using Dentology.Client.Features.Schedule;
using Dentology.Contracts.Dtos.Scheduling;

namespace Dentology.Client.Tests.Features.Schedule;

/// <summary>Live updates without a hub: tests push changes with <see cref="PushAsync"/>.</summary>
internal sealed class FakeScheduleLiveUpdates : IScheduleLiveUpdates
{
    public event Func<ScheduleChangedMessage, Task>? Changed;

    public event Action? LiveChanged;

    public bool IsLive { get; set; } = true;

    public List<Guid> WatchedBranches { get; } = [];

    /// <summary>Set to keep WatchBranchAsync pending, like a hub that is still connecting.</summary>
    public TaskCompletionSource? Connecting { get; set; }

    public Task WatchBranchAsync(Guid branchId, CancellationToken cancellationToken = default)
    {
        WatchedBranches.Add(branchId);
        return Connecting?.Task ?? Task.CompletedTask;
    }

    public Task PushAsync(ScheduleChangedMessage message) => Changed?.Invoke(message) ?? Task.CompletedTask;

    public void SetLive(bool isLive)
    {
        IsLive = isLive;
        LiveChanged?.Invoke();
    }
}
