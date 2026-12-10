using Dentology.Contracts.Dtos.Auth;
using Dentology.Contracts.Dtos.Branches;
using Dentology.Contracts.Dtos.Clinics;
using Dentology.Contracts.Dtos.Users;
using Dentology.Domain.Identity;

namespace Dentology.Application.Common;

/// <summary>Manual entity → DTO mapping for the identity module (no mapping library, work plan §5.3).</summary>
internal static class IdentityMappings
{
    public static UserDto ToDto(this User user)
        => new(user.Id, user.Email, user.FullName, user.Role.ToString(), user.BranchId, user.IsActive);

    public static CurrentUserDto ToCurrentUserDto(this User user, string clinicName)
        => new(user.Id, user.Email, user.FullName, user.Role.ToString(), user.ClinicId, clinicName, user.BranchId);

    public static BranchDto ToDto(this Branch branch)
        => new(branch.Id, branch.Name, branch.Address, branch.Phone, branch.TimeZoneId);

    public static ClinicDto ToDto(this Clinic clinic) => new(clinic.Id, clinic.Name, clinic.TaxId);
}
