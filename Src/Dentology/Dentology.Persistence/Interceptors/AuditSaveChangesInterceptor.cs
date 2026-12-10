using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Dentology.Domain.Auditing;
using Dentology.Domain.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Dentology.Persistence.Interceptors;

/// <summary>
/// Runs before every save:
/// <list type="bullet">
/// <item>assigns the current clinic to new entities that have none (and refuses a save without a tenant);</item>
/// <item>fills <c>CreatedAt/By</c> and <c>UpdatedAt/By</c>;</item>
/// <item>turns deletes into soft deletes (nothing is physically removed);</item>
/// <item>writes an <see cref="AuditLog"/> row per change to an <see cref="IAuditedEntity"/>.</item>
/// </list>
/// </summary>
public sealed class AuditSaveChangesInterceptor(ICurrentUserContext currentUser, TimeProvider timeProvider)
    : SaveChangesInterceptor
{
    public const string SystemUser = "system";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Apply(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Apply(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Apply(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var userId = currentUser.UserId;
        var actor = userId?.ToString() ?? SystemUser;
        var auditEntries = new List<AuditLog>();

        foreach (var entry in context.ChangeTracker.Entries<BaseEntity>().ToList())
        {
            if (entry.State is EntityState.Unchanged or EntityState.Detached)
            {
                continue;
            }

            var action = Prepare(entry, now, actor);
            if (entry.Entity is IAuditedEntity && CreateAuditLog(entry, action, userId, now) is { } log)
            {
                auditEntries.Add(log);
            }
        }

        context.AddRange(auditEntries);
    }

    private AuditAction Prepare(EntityEntry<BaseEntity> entry, DateTime now, string actor)
    {
        var entity = entry.Entity;

        if (entry.State == EntityState.Added)
        {
            if (entity.ClinicId == Guid.Empty)
            {
                entity.ClinicId = currentUser.ClinicId
                    ?? throw new InvalidOperationException(
                        $"Cannot save a new {entity.GetType().Name} without a clinic: no current tenant.");
            }

            entity.CreatedAt = now;
            entity.CreatedBy = actor;
            return AuditAction.Created;
        }

        if (entry.State == EntityState.Deleted)
        {
            entry.State = EntityState.Modified;
            entity.MarkAsDeleted(now);
        }

        // The tenant of a row never changes.
        entry.Property(e => e.ClinicId).IsModified = false;
        entity.UpdatedAt = now;
        entity.UpdatedBy = actor;
        return entity.IsDeleted && entry.Property(e => e.IsDeleted).IsModified ? AuditAction.Deleted : AuditAction.Updated;
    }

    private static AuditLog? CreateAuditLog(EntityEntry<BaseEntity> entry, AuditAction action, Guid? userId, DateTime now)
    {
        var changes = new Dictionary<string, object?>();

        foreach (var property in entry.Properties)
        {
            var name = property.Metadata.Name;
            if (IsAuditFieldOrIgnored(entry.Entity.GetType(), name))
            {
                continue;
            }

            if (action == AuditAction.Created)
            {
                changes[name] = new { New = property.CurrentValue };
            }
            else if (property.IsModified && !Equals(property.OriginalValue, property.CurrentValue))
            {
                changes[name] = new { Old = property.OriginalValue, New = property.CurrentValue };
            }
        }

        if (action == AuditAction.Updated && changes.Count == 0)
        {
            return null;
        }

        var log = new AuditLog(
            entry.Metadata.ClrType.Name,
            entry.Entity.Id,
            action,
            JsonSerializer.Serialize(changes, JsonOptions),
            userId,
            now)
        {
            ClinicId = entry.Entity.ClinicId,
            CreatedAt = now,
            CreatedBy = userId?.ToString() ?? SystemUser,
        };
        return log;
    }

    private static bool IsAuditFieldOrIgnored(Type entityType, string propertyName)
    {
        if (propertyName is nameof(BaseEntity.Id) or nameof(BaseEntity.ClinicId)
            or nameof(BaseEntity.CreatedAt) or nameof(BaseEntity.CreatedBy)
            or nameof(BaseEntity.UpdatedAt) or nameof(BaseEntity.UpdatedBy)
            or nameof(BaseEntity.DeletedAt))
        {
            return true;
        }

        return entityType.GetProperty(propertyName)?.GetCustomAttribute<AuditIgnoreAttribute>() is not null;
    }
}
