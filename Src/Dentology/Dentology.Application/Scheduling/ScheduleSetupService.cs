using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Domain.Identity;
using Dentology.Domain.Repository;
using Dentology.Domain.Scheduling;
using Dentology.Infrastructure.Exceptions;

namespace Dentology.Application.Scheduling;

public interface IScheduleSetupService
{
    Task<IReadOnlyList<ChairDto>> GetChairsAsync(Guid? branchId, CancellationToken cancellationToken = default);

    Task<ChairDto> CreateChairAsync(SaveChairRequest request, CancellationToken cancellationToken = default);

    Task<ChairDto> UpdateChairAsync(Guid id, SaveChairRequest request, CancellationToken cancellationToken = default);

    /// <summary>Users with the Dentist role, active first, with their weekly hours.</summary>
    Task<IReadOnlyList<DentistDto>> GetDentistsAsync(CancellationToken cancellationToken = default);

    Task<DentistDto> SaveWorkingPeriodsAsync(Guid dentistId, SaveWorkingPeriodsRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Settings behind the agenda: chairs per branch and each dentist's weekly hours.</summary>
public sealed class ScheduleSetupService(
    IRepository<Branch> branches,
    IUserRepository users,
    ISchedulingRepository scheduling,
    IUnitOfWork unitOfWork) : IScheduleSetupService
{
    public async Task<IReadOnlyList<ChairDto>> GetChairsAsync(Guid? branchId, CancellationToken cancellationToken = default)
    {
        var chairs = await scheduling.GetChairsAsync(branchId, cancellationToken).ConfigureAwait(false);
        return [.. chairs.OrderBy(c => c.SortOrder).ThenBy(c => c.Name, StringComparer.CurrentCulture).Select(c => c.ToDto())];
    }

    public async Task<ChairDto> CreateChairAsync(SaveChairRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await EnsureBranchAsync(request.BranchId, cancellationToken).ConfigureAwait(false);
        await EnsureNameFreeAsync(request.BranchId, request.Name, null, cancellationToken).ConfigureAwait(false);
        var chair = new Chair(request.BranchId, request.Name, request.SortOrder);
        chair.Update(request.Name, request.SortOrder, request.IsActive);
        await scheduling.AddChairAsync(chair, cancellationToken).ConfigureAwait(false);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return chair.ToDto();
    }

    public async Task<ChairDto> UpdateChairAsync(Guid id, SaveChairRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chair = await scheduling.GetChairAsync(id, cancellationToken).ConfigureAwait(false) ?? throw new NotFoundException("Chair", id);
        await EnsureNameFreeAsync(chair.BranchId, request.Name, id, cancellationToken).ConfigureAwait(false);
        chair.Update(request.Name, request.SortOrder, request.IsActive);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return chair.ToDto();
    }

    public async Task<IReadOnlyList<DentistDto>> GetDentistsAsync(CancellationToken cancellationToken = default)
    {
        var dentists = (await users.GetAllAsync(cancellationToken).ConfigureAwait(false)).Where(u => u.Role == UserRole.Dentist).ToList();
        var schedules = await scheduling.GetSchedulesAsync([.. dentists.Select(d => d.Id)], cancellationToken).ConfigureAwait(false);
        return
        [
            .. dentists
                .OrderByDescending(d => d.IsActive)
                .ThenBy(d => d.FullName, StringComparer.CurrentCulture)
                .Select(d => new DentistDto(d.Id, d.FullName, d.IsActive, SchedulingMappings.PeriodsOf(d.Id, schedules))),
        ];
    }

    public async Task<DentistDto> SaveWorkingPeriodsAsync(Guid dentistId, SaveWorkingPeriodsRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var dentist = await users.GetByIdAsync(dentistId, cancellationToken).ConfigureAwait(false);
        if (dentist is not { Role: UserRole.Dentist })
        {
            throw new NotFoundException("Dentist", dentistId);
        }

        foreach (var branchId in request.Periods.Select(p => p.BranchId).Distinct())
        {
            await EnsureBranchAsync(branchId, cancellationToken).ConfigureAwait(false);
        }

        if (request.Periods.Any(p => p.End <= p.Start || !Enum.IsDefined(p.DayOfWeek)))
        {
            throw new BusinessRuleException(SchedulingErrorCodes.InvalidTime, "Each period ends after it starts.");
        }

        var week = request.Periods.Select(p => new DentistSchedule(dentistId, p.BranchId, p.DayOfWeek, p.Start, p.End)).ToList();
        try
        {
            DentistSchedule.EnsureNoOverlap(week);
        }
        catch (ArgumentException exception)
        {
            throw new BusinessRuleException(SchedulingErrorCodes.WorkingPeriodsOverlap, exception.Message);
        }

        await scheduling.ReplaceSchedulesAsync(dentistId, week, cancellationToken).ConfigureAwait(false);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return new DentistDto(dentist.Id, dentist.FullName, dentist.IsActive, SchedulingMappings.PeriodsOf(dentistId, week));
    }

    private async Task EnsureBranchAsync(Guid branchId, CancellationToken cancellationToken)
    {
        _ = await branches.GetByIdAsync(branchId, cancellationToken).ConfigureAwait(false)
            ?? throw new BusinessRuleException(SchedulingErrorCodes.InvalidBranch, "The branch does not exist.");
    }

    private async Task EnsureNameFreeAsync(Guid branchId, string name, Guid? exceptId, CancellationToken cancellationToken)
    {
        var chairs = await scheduling.GetChairsAsync(branchId, cancellationToken).ConfigureAwait(false);
        if (chairs.Any(c => c.Id != exceptId && string.Equals(c.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            throw new ConflictException(SchedulingErrorCodes.ChairNameTaken, "The branch already has a chair with that name.");
        }
    }
}
