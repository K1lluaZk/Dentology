using Dentology.Domain.Identity;
using Dentology.Domain.Repository;
using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Infrastructure.Repositories;

public sealed class ClinicRepository(DentologyDbContext context) : BaseRepository<Clinic>(context), IClinicRepository
{
    public Task<string?> GetNameForSignInAsync(Guid clinicId, CancellationToken cancellationToken = default)
        => Set.IgnoreQueryFilters([DentologyDbContext.TenantFilter])
            .Where(c => c.Id == clinicId)
            .Select(c => c.Name)
            .FirstOrDefaultAsync(cancellationToken);
}
