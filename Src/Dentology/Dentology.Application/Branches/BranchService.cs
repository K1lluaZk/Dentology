using Dentology.Application.Common;
using Dentology.Contracts.Dtos.Branches;
using Dentology.Domain.Identity;
using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;

namespace Dentology.Application.Branches;

public interface IBranchService
{
    Task<IReadOnlyList<BranchDto>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<BranchDto> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<BranchDto> CreateAsync(SaveBranchRequest request, CancellationToken cancellationToken = default);

    Task<BranchDto> UpdateAsync(Guid id, SaveBranchRequest request, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

/// <summary>Branches of the current clinic. Other clinics' branches are invisible (404).</summary>
public sealed class BranchService(IRepository<Branch> branches, IUnitOfWork unitOfWork) : IBranchService
{
    public const string InvalidTimeZoneCode = "invalid_time_zone";

    public async Task<IReadOnlyList<BranchDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var all = await branches.GetAllAsync(cancellationToken).ConfigureAwait(false);
        return [.. all.OrderBy(b => b.Name, StringComparer.CurrentCulture).Select(b => b.ToDto())];
    }

    public async Task<BranchDto> GetAsync(Guid id, CancellationToken cancellationToken = default)
        => (await FindAsync(id, cancellationToken).ConfigureAwait(false)).ToDto();

    public async Task<BranchDto> CreateAsync(SaveBranchRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var branch = new Branch(request.Name, request.Address, request.Phone, ValidTimeZone(request.TimeZoneId));
        await branches.AddAsync(branch, cancellationToken).ConfigureAwait(false);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return branch.ToDto();
    }

    public async Task<BranchDto> UpdateAsync(Guid id, SaveBranchRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var branch = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        branch.Update(request.Name, request.Address, request.Phone, ValidTimeZone(request.TimeZoneId));
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return branch.ToDto();
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var branch = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        branches.Remove(branch);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<Branch> FindAsync(Guid id, CancellationToken cancellationToken)
        => await branches.GetByIdAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(nameof(Branch), id);

    private static string ValidTimeZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return Branch.DefaultTimeZoneId;
        }

        return TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId.Trim(), out _)
            ? timeZoneId.Trim()
            : throw new BusinessRuleException(InvalidTimeZoneCode, $"Unknown time zone '{timeZoneId}'.");
    }
}
