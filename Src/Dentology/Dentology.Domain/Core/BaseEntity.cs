namespace Dentology.Domain.Core;

/// <summary>
/// Base type for every persisted entity: identity, tenant, audit fields and soft delete.
/// Audit fields are filled by an EF Core interceptor (Sprint 1), never by hand.
/// </summary>
public abstract class BaseEntity
{
    public Guid Id { get; protected set; } = Guid.NewGuid();

    /// <summary>Owning clinic (tenant). Enforced through a global query filter.</summary>
    public Guid ClinicId { get; set; }

    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    public bool IsDeleted { get; private set; }
    public DateTime? DeletedAt { get; private set; }

    /// <summary>
    /// Soft-deletes the entity. Clinical and financial data is never physically removed.
    /// </summary>
    public void MarkAsDeleted(DateTime utcNow)
    {
        if (utcNow.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be in UTC.", nameof(utcNow));
        }

        if (IsDeleted)
        {
            return;
        }

        IsDeleted = true;
        DeletedAt = utcNow;
    }
}
