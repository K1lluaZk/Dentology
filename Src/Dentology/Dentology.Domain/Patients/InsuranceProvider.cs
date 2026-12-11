using Dentology.Domain.Core;

namespace Dentology.Domain.Patients;

/// <summary>An ARS (health insurer) the clinic works with. Each clinic keeps its own list.</summary>
public sealed class InsuranceProvider : BaseEntity, IAuditedEntity
{
    private InsuranceProvider()
    {
    }

    public InsuranceProvider(string name)
    {
        Update(name, isActive: true);
    }

    public string Name { get; private set; } = string.Empty;

    /// <summary>Inactive providers stay on existing patients but cannot be chosen for new ones.</summary>
    public bool IsActive { get; private set; }

    public void Update(string name, bool isActive)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name.Trim();
        IsActive = isActive;
    }
}
