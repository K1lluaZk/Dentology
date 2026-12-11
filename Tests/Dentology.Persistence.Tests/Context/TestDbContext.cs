using Dentology.Domain.Core;
using Dentology.Persistence.Context;
using Dentology.Persistence.Interceptors;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Persistence.Tests.Context;

internal sealed class TestEntity : BaseEntity
{
    public string Name { get; set; } = string.Empty;
}

internal sealed class AuditedTestEntity : BaseEntity, IAuditedEntity
{
    public string Name { get; set; } = string.Empty;

    [AuditIgnore]
    public string Secret { get; set; } = string.Empty;
}

/// <summary>
/// <see cref="DentologyDbContext"/> plus test entities, on an in-memory SQLite database, with the
/// audit interceptor. The connection stays open for the lifetime of the context so the database survives.
/// </summary>
internal sealed class TestDbContext : DentologyDbContext
{
    public static readonly DateTime Now = new(2026, 12, 10, 15, 30, 0, DateTimeKind.Utc);

    private readonly SqliteConnection _connection;

    private TestDbContext(SqliteConnection connection, TestCurrentUser currentUser)
        : base(
            new DbContextOptionsBuilder<TestDbContext>()
                .UseSqlite(connection)
                .AddInterceptors(new AuditSaveChangesInterceptor(currentUser, new FixedTimeProvider(Now)))
                .Options,
            currentUser)
    {
        _connection = connection;
        CurrentUser = currentUser;
    }

    public TestCurrentUser CurrentUser { get; }

    public DbSet<TestEntity> TestEntities => Set<TestEntity>();

    public DbSet<AuditedTestEntity> AuditedEntities => Set<AuditedTestEntity>();

    /// <summary>A context whose current user belongs to <paramref name="clinicId"/> (a new clinic by default).</summary>
    public static TestDbContext Create(Guid? clinicId = null)
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var context = new TestDbContext(connection, new TestCurrentUser
        {
            ClinicId = clinicId ?? Guid.NewGuid(),
            UserId = Guid.NewGuid(),
        });
        context.Database.EnsureCreated();
        return context;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TestEntity>();
        modelBuilder.Entity<AuditedTestEntity>();
        base.OnModelCreating(modelBuilder);
    }

    public override void Dispose()
    {
        base.Dispose();
        _connection.Dispose();
    }

    private sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow);
    }
}
