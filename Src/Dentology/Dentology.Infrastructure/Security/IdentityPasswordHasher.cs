using Dentology.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace Dentology.Infrastructure.Security;

/// <summary>ASP.NET Core Identity's hasher (PBKDF2, salted, versioned format).</summary>
public sealed class IdentityPasswordHasher : IPasswordHasher
{
    private readonly PasswordHasher<User> _hasher = new();

    public string Hash(User user, string password) => _hasher.HashPassword(user, password);

    public bool Verify(User user, string password)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (string.IsNullOrEmpty(user.PasswordHash))
        {
            return false;
        }

        return _hasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;
    }
}
