using Dentology.Domain.Identity;
using Dentology.Domain.Repository;
using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Infrastructure.Repositories;

public sealed class UserRepository(DentologyDbContext context) : BaseRepository<User>(context), IUserRepository
{
    public Task<User?> FindForSignInAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalized = User.Normalize(email);
        return Set.IgnoreQueryFilters([DentologyDbContext.TenantFilter])
            .FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, cancellationToken);
    }

    public Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken = default)
    {
        // Deleted users keep their email: the unique index covers them too.
        var normalized = User.Normalize(email);
        return Set.IgnoreQueryFilters()
            .AnyAsync(u => u.NormalizedEmail == normalized, cancellationToken);
    }
}
