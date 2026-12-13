using Dentology.Domain.Identity;

namespace Dentology.Domain.Repository;

public interface IRefreshTokenRepository
{
    /// <summary>Finds a token by hash in any clinic, with its user. The cookie carries no tenant.</summary>
    Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    /// <summary>The user's tokens that are neither revoked nor expired.</summary>
    Task<IReadOnlyList<RefreshToken>> GetActiveForUserAsync(Guid userId, DateTime utcNow, CancellationToken cancellationToken = default);

    Task AddAsync(RefreshToken token, CancellationToken cancellationToken = default);
}
