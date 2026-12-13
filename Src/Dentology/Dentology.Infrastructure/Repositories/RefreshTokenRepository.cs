using Dentology.Domain.Identity;
using Dentology.Domain.Repository;
using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Infrastructure.Repositories;

public sealed class RefreshTokenRepository(DentologyDbContext context) : IRefreshTokenRepository
{
    public Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken = default)
        => context.RefreshTokens
            .IgnoreQueryFilters([DentologyDbContext.TenantFilter])
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

    public async Task<IReadOnlyList<RefreshToken>> GetActiveForUserAsync(Guid userId, DateTime utcNow, CancellationToken cancellationToken = default)
        => await context.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null && t.ExpiresAt > utcNow)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task AddAsync(RefreshToken token, CancellationToken cancellationToken = default)
        => await context.RefreshTokens.AddAsync(token, cancellationToken).ConfigureAwait(false);
}
