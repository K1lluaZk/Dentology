using System.ComponentModel.DataAnnotations;

namespace Dentology.Contracts.Dtos.Users;

public sealed record UserDto(Guid Id, string Email, string FullName, string Role, Guid? BranchId, bool IsActive)
{
    /// <summary>Locked after too many wrong passwords; an admin unlocks it by setting a new password.</summary>
    public bool IsLockedOut { get; init; }
}

/// <summary>An admin sets a new password for a staff account (it also unlocks it and signs it out everywhere).</summary>
public sealed class ResetPasswordRequest
{
    /// <summary>At least 8 characters with a letter and a digit.</summary>
    [Required]
    [StringLength(128, MinimumLength = 8)]
    public string NewPassword { get; set; } = string.Empty;
}

public sealed class CreateUserRequest
{
    [Required]
    [EmailAddress]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [StringLength(200)]
    public string FullName { get; set; } = string.Empty;

    /// <summary>One of <see cref="Auth.Roles.All"/>.</summary>
    [Required]
    public string Role { get; set; } = string.Empty;

    public Guid? BranchId { get; set; }

    /// <summary>At least 8 characters with a letter and a digit.</summary>
    [Required]
    [StringLength(128, MinimumLength = 8)]
    public string Password { get; set; } = string.Empty;
}

public sealed class UpdateUserRequest
{
    [Required]
    [StringLength(200)]
    public string FullName { get; set; } = string.Empty;

    [Required]
    public string Role { get; set; } = string.Empty;

    public Guid? BranchId { get; set; }

    public bool IsActive { get; set; } = true;
}
