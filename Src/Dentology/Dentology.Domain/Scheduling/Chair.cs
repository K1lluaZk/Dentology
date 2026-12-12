using Dentology.Domain.Core;

namespace Dentology.Domain.Scheduling;

/// <summary>Sillón: a dental chair of a branch. Appointments are shown in one column per chair.</summary>
public sealed class Chair : BaseEntity, IAuditedEntity
{
    public const int NameMaxLength = 50;

    private Chair()
    {
    }

    public Chair(Guid branchId, string name, int sortOrder = 0)
    {
        BranchId = branchId;
        Update(name, sortOrder, isActive: true);
    }

    public Guid BranchId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    /// <summary>Column order in the agenda (lower first).</summary>
    public int SortOrder { get; private set; }

    /// <summary>Inactive chairs keep their past appointments but take no new ones.</summary>
    public bool IsActive { get; private set; }

    public void Update(string name, int sortOrder, bool isActive)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var trimmed = name.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(trimmed.Length, NameMaxLength, nameof(name));
        Name = trimmed;
        SortOrder = sortOrder;
        IsActive = isActive;
    }
}
