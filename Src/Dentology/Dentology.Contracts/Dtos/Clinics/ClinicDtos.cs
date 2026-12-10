using System.ComponentModel.DataAnnotations;

namespace Dentology.Contracts.Dtos.Clinics;

public sealed record ClinicDto(Guid Id, string Name, string? TaxId);

public sealed class UpdateClinicRequest
{
    [Required]
    [StringLength(200)]
    public string Name { get; set; } = string.Empty;

    /// <summary>RNC.</summary>
    [StringLength(20)]
    public string? TaxId { get; set; }
}
