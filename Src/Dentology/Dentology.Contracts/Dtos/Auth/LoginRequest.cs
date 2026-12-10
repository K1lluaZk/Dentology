using System.ComponentModel.DataAnnotations;

namespace Dentology.Contracts.Dtos.Auth;

public sealed class LoginRequest
{
    [Required]
    [EmailAddress]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [StringLength(128)]
    public string Password { get; set; } = string.Empty;

    /// <summary>"Mantener sesión iniciada": the refresh cookie survives closing the browser.</summary>
    public bool RememberMe { get; set; }
}
