using Dentology.Domain.Core;

namespace Dentology.Domain.Identity;

/// <summary>The tenant. A clinic is its own tenant: <see cref="BaseEntity.ClinicId"/> equals <see cref="BaseEntity.Id"/>.</summary>
public sealed class Clinic : BaseEntity, IAuditedEntity
{
    private Clinic()
    {
    }

    public Clinic(string name, string? taxId = null)
    {
        ClinicId = Id;
        Update(name, taxId);
    }

    public string Name { get; private set; } = string.Empty;

    /// <summary>RNC (Dominican tax id), optional until invoicing (Phase 2).</summary>
    public string? TaxId { get; private set; }

    public void Update(string name, string? taxId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name.Trim();
        TaxId = string.IsNullOrWhiteSpace(taxId) ? null : taxId.Trim();
    }
}
