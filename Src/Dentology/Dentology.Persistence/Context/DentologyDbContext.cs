using System.Linq.Expressions;
using Dentology.Domain.Core;
using Dentology.Persistence.Conventions;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Persistence.Context;

/// <summary>
/// EF Core context for the whole application (SQLite for now, see docs/decisions.md D5).
/// Entity configurations live in <c>Configurations/</c> as <c>IEntityTypeConfiguration</c> classes.
/// </summary>
public class DentologyDbContext : DbContext
{
    /// <summary>Name of the global query filter that hides soft-deleted rows.</summary>
    public const string SoftDeleteFilter = "SoftDelete";

    public DentologyDbContext(DbContextOptions<DentologyDbContext> options)
        : base(options)
    {
    }

    /// <summary>For derived contexts (tests) that need their own options type.</summary>
    protected DentologyDbContext(DbContextOptions options)
        : base(options)
    {
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        // SQLite does not keep DateTime.Kind; every date in the database is UTC.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(DentologyDbContext).Assembly);
        ApplySoftDeleteFilter(modelBuilder);
    }

    /// <summary>
    /// Hides soft-deleted rows from every query on a <see cref="BaseEntity"/> type.
    /// Named filter, so the tenant filter (Sprint 1) can be added next to it.
    /// Use <c>IgnoreQueryFilters([SoftDeleteFilter])</c> to see deleted rows (audit, restore).
    /// </summary>
    private static void ApplySoftDeleteFilter(ModelBuilder modelBuilder)
    {
        var rootEntityTypes = modelBuilder.Model.GetEntityTypes()
            .Where(type => typeof(BaseEntity).IsAssignableFrom(type.ClrType) && type.BaseType is null)
            .ToList();

        foreach (var entityType in rootEntityTypes)
        {
            var entity = Expression.Parameter(entityType.ClrType, "entity");
            var isNotDeleted = Expression.Lambda(
                Expression.Not(Expression.Property(entity, nameof(BaseEntity.IsDeleted))),
                entity);

            modelBuilder.Entity(entityType.ClrType).HasQueryFilter(SoftDeleteFilter, isNotDeleted);
        }
    }
}
