using Dentology.Domain.Identity;

namespace Dentology.Domain.Repository;

public interface IClinicRepository : IRepository<Clinic>
{
    /// <summary>Name of any clinic, for the sign-in response (no tenant yet).</summary>
    Task<string?> GetNameForSignInAsync(Guid clinicId, CancellationToken cancellationToken = default);
}
