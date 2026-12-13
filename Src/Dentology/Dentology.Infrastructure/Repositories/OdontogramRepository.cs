using Dentology.Domain.Clinical;
using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Infrastructure.Repositories;

/// <summary>Odontogram versions of the current clinic (tenant filter). Never saves.</summary>
public sealed class OdontogramRepository(DentologyDbContext context) : IOdontogramRepository
{
    public Task<OdontogramVersion?> GetCurrentAsync(Guid patientId, CancellationToken cancellationToken = default)
        => context.OdontogramVersions
            .Where(v => v.PatientId == patientId)
            .OrderByDescending(v => v.Number)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<OdontogramVersion?> GetVersionAsync(Guid patientId, int number, CancellationToken cancellationToken = default)
        => context.OdontogramVersions.FirstOrDefaultAsync(v => v.PatientId == patientId && v.Number == number, cancellationToken);

    public async Task<IReadOnlyList<OdontogramVersion>> GetVersionsAsync(Guid patientId, CancellationToken cancellationToken = default)
        => await context.OdontogramVersions
            .Where(v => v.PatientId == patientId)
            .OrderByDescending(v => v.Number)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task AddAsync(OdontogramVersion version, CancellationToken cancellationToken = default)
        => await context.OdontogramVersions.AddAsync(version, cancellationToken).ConfigureAwait(false);
}
