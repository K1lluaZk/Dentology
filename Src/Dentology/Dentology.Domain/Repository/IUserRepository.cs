using Dentology.Domain.Identity;

namespace Dentology.Domain.Repository;

public interface IUserRepository : IRepository<User>
{
    /// <summary>
    /// Finds a user by email in any clinic. Only for sign-in, before the tenant is known.
    /// </summary>
    Task<User?> FindForSignInAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>True when any clinic already has a user with this email.</summary>
    Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken = default);
}
