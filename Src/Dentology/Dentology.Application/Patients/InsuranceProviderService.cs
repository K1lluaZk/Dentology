using Dentology.Contracts.Dtos.Patients;
using Dentology.Domain.Patients;
using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;

namespace Dentology.Application.Patients;

public interface IInsuranceProviderService
{
    Task<IReadOnlyList<InsuranceProviderDto>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<InsuranceProviderDto> CreateAsync(SaveInsuranceProviderRequest request, CancellationToken cancellationToken = default);

    Task<InsuranceProviderDto> UpdateAsync(Guid id, SaveInsuranceProviderRequest request, CancellationToken cancellationToken = default);
}

/// <summary>The ARS list of the current clinic. Insurers are deactivated, never deleted.</summary>
public sealed class InsuranceProviderService(IRepository<InsuranceProvider> providers, IUnitOfWork unitOfWork)
    : IInsuranceProviderService
{
    public async Task<IReadOnlyList<InsuranceProviderDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var all = await providers.GetAllAsync(cancellationToken).ConfigureAwait(false);
        return [.. all.OrderBy(p => p.Name, StringComparer.CurrentCulture).Select(p => p.ToDto())];
    }

    public async Task<InsuranceProviderDto> CreateAsync(SaveInsuranceProviderRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await EnsureNameIsFreeAsync(request.Name, null, cancellationToken).ConfigureAwait(false);
        var provider = new InsuranceProvider(request.Name);
        provider.Update(request.Name, request.IsActive);
        await providers.AddAsync(provider, cancellationToken).ConfigureAwait(false);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return provider.ToDto();
    }

    public async Task<InsuranceProviderDto> UpdateAsync(Guid id, SaveInsuranceProviderRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var provider = await providers.GetByIdAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(nameof(InsuranceProvider), id);
        await EnsureNameIsFreeAsync(request.Name, id, cancellationToken).ConfigureAwait(false);
        provider.Update(request.Name, request.IsActive);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return provider.ToDto();
    }

    private async Task EnsureNameIsFreeAsync(string name, Guid? exceptId, CancellationToken cancellationToken)
    {
        var all = await providers.GetAllAsync(cancellationToken).ConfigureAwait(false);
        if (all.Any(p => p.Id != exceptId && string.Equals(p.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            throw new ConflictException(PatientErrorCodes.InsuranceProviderExists, "An insurance provider with this name already exists.");
        }
    }
}
