using Dentology.Domain.Core;

namespace Dentology.Domain.Auditing;

public enum AuditAction
{
    Created,
    Updated,
    Deleted,
}

/// <summary>One change to an <see cref="IAuditedEntity"/>. Written by the audit interceptor, never edited.</summary>
public sealed class AuditLog : BaseEntity
{
    private AuditLog()
    {
    }

    public AuditLog(string entityName, Guid entityId, AuditAction action, string changes, Guid? userId, DateTime occurredAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entityName);
        EntityName = entityName;
        EntityId = entityId;
        Action = action;
        Changes = changes ?? throw new ArgumentNullException(nameof(changes));
        UserId = userId;
        OccurredAt = occurredAt;
    }

    public string EntityName { get; private set; } = string.Empty;

    public Guid EntityId { get; private set; }

    public AuditAction Action { get; private set; }

    /// <summary>JSON: property name → { old, new }.</summary>
    public string Changes { get; private set; } = string.Empty;

    /// <summary>Who made the change; null for system changes (seeding).</summary>
    public Guid? UserId { get; private set; }

    public DateTime OccurredAt { get; private set; }
}
