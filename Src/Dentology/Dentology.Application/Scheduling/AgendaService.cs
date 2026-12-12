using Dentology.Application.Common;
using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Domain.Core;
using Dentology.Domain.Identity;
using Dentology.Domain.Repository;
using Dentology.Domain.Scheduling;
using Dentology.Infrastructure.Exceptions;

namespace Dentology.Application.Scheduling;

public interface IAgendaService
{
    /// <summary>One day of one branch (the user's branch, or the first one, when none is given).</summary>
    Task<AgendaDto> GetDayAsync(DateOnly? date, Guid? branchId, CancellationToken cancellationToken = default);

    Task<BlockedSlotDto> BlockAsync(CreateBlockedSlotRequest request, CancellationToken cancellationToken = default);

    Task UnblockAsync(Guid id, CancellationToken cancellationToken = default);
}

/// <summary>The agenda screen: a day per branch, and the blocked slots drawn on it.</summary>
public sealed class AgendaService(
    IRepository<Branch> branches,
    IUserRepository users,
    ISchedulingRepository scheduling,
    ISchedulingLookup lookup,
    IUnitOfWork unitOfWork,
    ICurrentUserContext currentUser,
    IScheduleNotifier notifier,
    TimeProvider timeProvider) : IAgendaService
{
    public async Task<AgendaDto> GetDayAsync(DateOnly? date, Guid? branchId, CancellationToken cancellationToken = default)
    {
        var all = (await branches.GetAllAsync(cancellationToken).ConfigureAwait(false))
            .OrderBy(b => b.Name, StringComparer.CurrentCulture)
            .ToList();
        var branch = await PickBranchAsync(all, branchId, cancellationToken).ConfigureAwait(false);
        var clock = BranchClock.For(branch);
        var day = date ?? clock.Today(timeProvider);
        var (from, to) = clock.DayInUtc(day);

        var chairs = await scheduling.GetChairsAsync(branch.Id, cancellationToken).ConfigureAwait(false);
        var dentists = (await users.GetAllAsync(cancellationToken).ConfigureAwait(false))
            .Where(u => u.Role == UserRole.Dentist && u.IsActive)
            .OrderBy(u => u.FullName, StringComparer.CurrentCulture)
            .ToList();
        var schedules = await scheduling.GetSchedulesAsync([.. dentists.Select(d => d.Id)], cancellationToken).ConfigureAwait(false);
        var appointments = await scheduling.GetAppointmentsAsync(branch.Id, from, to, cancellationToken).ConfigureAwait(false);
        var blocks = await scheduling.GetBlocksAsync(branch.Id, from, to, cancellationToken).ConfigureAwait(false);

        return new AgendaDto(
            day,
            branch.Id,
            clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime),
            [.. all.Select(b => new BranchOptionDto(b.Id, b.Name))],
            [.. chairs.Where(c => c.IsActive).OrderBy(c => c.SortOrder).ThenBy(c => c.Name, StringComparer.CurrentCulture).Select(c => c.ToDto())],
            [.. dentists.Select(d => new AgendaDentistDto(d.Id, d.FullName, SchedulingMappings.PeriodsOf(d.Id, schedules)))],
            await lookup.ToDtosAsync([.. appointments.OrderBy(a => a.StartsAt)], clock, cancellationToken).ConfigureAwait(false),
            [.. blocks.OrderBy(b => b.StartsAt).Select(b => b.ToDto(clock))]);
    }

    public async Task<BlockedSlotDto> BlockAsync(CreateBlockedSlotRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await lookup.EnsureMayActForAsync(request.DentistId, cancellationToken).ConfigureAwait(false);
        if (request.ChairId is not null && request.DentistId is not null)
        {
            throw new BusinessRuleException(SchedulingErrorCodes.InvalidTime, "Block a chair or a dentist, not both.");
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new BusinessRuleException(SchedulingErrorCodes.ReasonRequired, "Say why the slot is blocked.");
        }

        var branch = await lookup.BranchAsync(request.BranchId, cancellationToken).ConfigureAwait(false);
        await lookup.ChairAsync(request.ChairId, branch.Id, cancellationToken).ConfigureAwait(false);
        if (request.DentistId is { } dentistId)
        {
            await lookup.DentistAsync(dentistId, cancellationToken).ConfigureAwait(false);
        }

        var clock = BranchClock.For(branch);
        if (request.End <= request.Start || request.End - request.Start > TimeSpan.FromDays(31))
        {
            throw new BusinessRuleException(SchedulingErrorCodes.InvalidTime, "The block ends after it starts and lasts at most 31 days.");
        }

        var block = new BlockedSlot(branch.Id, request.ChairId, request.DentistId, clock.ToUtc(request.Start), clock.ToUtc(request.End), request.Reason);
        var appointments = await scheduling.GetAppointmentsAsync(branch.Id, block.StartsAt, block.EndsAt, cancellationToken).ConfigureAwait(false);
        var covered = SchedulingRules.CoveredBy(block, appointments);
        if (covered.Count > 0)
        {
            throw new SchedulingConflictException(SchedulingErrorCodes.BlockCoversAppointments, covered[0].Id);
        }

        await scheduling.AddBlockAsync(block, cancellationToken).ConfigureAwait(false);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        await NotifyAsync(block, clock, cancellationToken).ConfigureAwait(false);
        return block.ToDto(clock);
    }

    public async Task UnblockAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var block = await scheduling.GetBlockAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException("BlockedSlot", id);
        await lookup.EnsureMayActForAsync(block.DentistId, cancellationToken).ConfigureAwait(false);
        scheduling.RemoveBlock(block);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        var branch = await lookup.BranchAsync(block.BranchId, cancellationToken).ConfigureAwait(false);
        await NotifyAsync(block, BranchClock.For(branch), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Every local day the block touches (a block lasts at most 31 days).</summary>
    private async Task NotifyAsync(BlockedSlot block, BranchClock clock, CancellationToken cancellationToken)
    {
        var first = DateOnly.FromDateTime(clock.ToLocal(block.StartsAt));
        var last = DateOnly.FromDateTime(clock.ToLocal(block.EndsAt.AddTicks(-1)));
        for (var day = first; day <= last; day = day.AddDays(1))
        {
            await notifier.BranchChangedAsync(block.BranchId, day, null, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<Branch> PickBranchAsync(List<Branch> all, Guid? branchId, CancellationToken cancellationToken)
    {
        if (branchId is { } id)
        {
            return all.FirstOrDefault(b => b.Id == id) ?? throw new NotFoundException("Branch", id);
        }

        var me = await users.GetByIdAsync(currentUser.RequireUserId(), cancellationToken).ConfigureAwait(false);
        return all.FirstOrDefault(b => b.Id == me?.BranchId)
            ?? (all.Count > 0 ? all[0] : null)
            ?? throw new BusinessRuleException(SchedulingErrorCodes.InvalidBranch, "The clinic has no branch yet.");
    }
}
