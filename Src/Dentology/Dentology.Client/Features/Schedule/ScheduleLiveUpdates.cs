using Dentology.Client.Shared.Auth;
using Dentology.Contracts.Dtos.Scheduling;
using Microsoft.AspNetCore.SignalR.Client;

namespace Dentology.Client.Features.Schedule;

/// <summary>
/// Live agenda changes from the API's ScheduleHub: the agenda and the waiting room reload when
/// someone else changes the branch they show. When the hub is unreachable the pages still work;
/// they just stop updating on their own (IsLive is false and the "live" badge goes away).
/// </summary>
public interface IScheduleLiveUpdates
{
    /// <summary>Raised for every change in the watched branch, on any day.</summary>
    event Func<ScheduleChangedMessage, Task>? Changed;

    /// <summary>Raised when <see cref="IsLive"/> changes.</summary>
    event Action? LiveChanged;

    bool IsLive { get; }

    /// <summary>Connects if needed and follows this branch (one branch at a time).</summary>
    Task WatchBranchAsync(Guid branchId, CancellationToken cancellationToken = default);
}

public sealed class ScheduleLiveUpdates(ISessionService session, Uri hubUrl) : IScheduleLiveUpdates, IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private HubConnection? _connection;
    private Guid? _branchId;

    public event Func<ScheduleChangedMessage, Task>? Changed;

    public event Action? LiveChanged;

    public bool IsLive => _connection?.State == HubConnectionState.Connected;

    public async Task WatchBranchAsync(Guid branchId, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _branchId = branchId;
            _connection ??= Build();
            if (_connection.State == HubConnectionState.Disconnected)
            {
                await _connection.StartAsync(cancellationToken);
                LiveChanged?.Invoke();
            }

            if (_connection.State == HubConnectionState.Connected)
            {
                await _connection.InvokeAsync(ScheduleHubContract.JoinBranch, branchId, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or OperationCanceledException)
        {
            // The API or the hub is down: the pages keep working without live updates.
            LiveChanged?.Invoke();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        _gate.Dispose();
    }

    private HubConnection Build()
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(hubUrl, options => options.AccessTokenProvider = () => session.GetAccessTokenAsync())
            .WithAutomaticReconnect()
            .Build();
        connection.On<ScheduleChangedMessage>(ScheduleHubContract.ScheduleChanged, OnChangedAsync);
        connection.Reconnecting += _ => Notify();
        connection.Closed += _ => Notify();
        connection.Reconnected += async _ =>
        {
            // A new connection id lost its group: join again, then let pages reload what they missed.
            if (_branchId is { } branchId)
            {
                await connection.InvokeAsync(ScheduleHubContract.JoinBranch, branchId);
            }

            await Notify();
        };
        return connection;
    }

    private Task Notify()
    {
        LiveChanged?.Invoke();
        return Task.CompletedTask;
    }

    private async Task OnChangedAsync(ScheduleChangedMessage message)
    {
        if (message.BranchId != _branchId || Changed is null)
        {
            return;
        }

        foreach (var handler in Changed.GetInvocationList().Cast<Func<ScheduleChangedMessage, Task>>())
        {
            await handler(message);
        }
    }
}
