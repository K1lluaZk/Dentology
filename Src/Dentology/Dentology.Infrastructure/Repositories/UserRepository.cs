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

    public async Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        // Deleted users still sign what they did in the past.
        var wanted = ids.Distinct().ToList();
        if (wanted.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        return await Set.IgnoreQueryFilters([DentologyDbContext.SoftDeleteFilter])
            .Where(u => wanted.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken)
            .ConfigureAwait(false);
    }
}
