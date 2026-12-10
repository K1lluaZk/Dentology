using System.ComponentModel.DataAnnotations;

namespace Dentology.Contracts.Dtos.Branches;

public sealed record BranchDto(Guid Id, string Name, string? Address, string? Phone, string TimeZoneId);

public sealed class SaveBranchRequest
{
    [Required]
    [StringLength(200)]
    public string Name { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Address { get; set; }

    [StringLength(30)]
    public string? Phone { get; set; }

    /// <summary>IANA time zone; defaults to America/Santo_Domingo.</summary>
    [StringLength(64)]
    public string? TimeZoneId { get; set; }
}
