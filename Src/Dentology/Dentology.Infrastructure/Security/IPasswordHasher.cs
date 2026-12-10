using Dentology.Domain.Identity;

namespace Dentology.Infrastructure.Security;

public interface IPasswordHasher
{
    string Hash(User user, string password);

    bool Verify(User user, string password);
}
