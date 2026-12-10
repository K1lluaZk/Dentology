using Dentology.Domain.Core;

namespace Dentology.Domain.Identity;

/// <summary>
/// A refresh token sent to the browser in an httpOnly cookie. Only its SHA-256 hash is stored.
/// Each refresh rotates it: the old one is revoked and points at its replacement.
/// </summary>
public sealed class RefreshToken : BaseEntity
{
    private RefreshToken()
    {
    }

    public RefreshToken(Guid userId, string tokenHash, DateTime expiresAt, bool isPersistent)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        if (expiresAt.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be in UTC.", nameof(expiresAt));
        }

        UserId = userId;
        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
        IsPersistent = isPersistent;
    }

    public Guid UserId { get; private set; }

    public User? User { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public DateTime ExpiresAt { get; private set; }

    /// <summary>"Keep me signed in": the cookie outlives the browser session.</summary>
    public bool IsPersistent { get; private set; }

    public DateTime? RevokedAt { get; private set; }

    public Guid? ReplacedByTokenId { get; private set; }

    public bool IsActive(DateTime utcNow) => RevokedAt is null && ExpiresAt > utcNow;

    public void Revoke(DateTime utcNow, Guid? replacedByTokenId = null)
    {
        if (RevokedAt is not null)
        {
            return;
        }

        RevokedAt = utcNow;
        ReplacedByTokenId = replacedByTokenId;
    }
}
