using Dentology.Domain.Identity;

namespace Dentology.Infrastructure.Security;

public sealed record AccessToken(string Value, DateTime ExpiresAt);

public interface ITokenService
{
    AccessToken CreateAccessToken(User user);

    /// <summary>A new random refresh token (to send to the browser) and its hash (to store).</summary>
    (string Token, string Hash) CreateRefreshToken();

    string HashRefreshToken(string token);
}
