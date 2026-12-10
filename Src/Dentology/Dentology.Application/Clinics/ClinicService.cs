using Dentology.Application.Common;
using Dentology.Contracts.Dtos.Clinics;
using Dentology.Domain.Core;
using Dentology.Domain.Identity;
using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;

namespace Dentology.Application.Clinics;

public interface IClinicService
{
    Task<ClinicDto> GetCurrentAsync(CancellationToken cancellationToken = default);

    Task<ClinicDto> UpdateCurrentAsync(UpdateClinicRequest request, CancellationToken cancellationToken = default);
}

/// <summary>The signed-in user's clinic. Creating clinics is not offered yet (one per install for now).</summary>
public sealed class ClinicService(IClinicRepository clinics, IUnitOfWork unitOfWork, ICurrentUserContext currentUser)
    : IClinicService
{
    public async Task<ClinicDto> GetCurrentAsync(CancellationToken cancellationToken = default)
        => (await FindCurrentAsync(cancellationToken).ConfigureAwait(false)).ToDto();

    public async Task<ClinicDto> UpdateCurrentAsync(UpdateClinicRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var clinic = await FindCurrentAsync(cancellationToken).ConfigureAwait(false);
        clinic.Update(request.Name, request.TaxId);
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return clinic.ToDto();
    }

    private async Task<Clinic> FindCurrentAsync(CancellationToken cancellationToken)
    {
        var clinicId = currentUser.RequireClinicId();
        return await clinics.GetByIdAsync(clinicId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(nameof(Clinic), clinicId);
    }
}
