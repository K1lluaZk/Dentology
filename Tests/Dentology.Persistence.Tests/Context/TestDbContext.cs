using Dentology.Domain.Core;
using Dentology.Persistence.Context;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Persistence.Tests.Context;

internal sealed class TestEntity : BaseEntity
{
    public string Name { get; set; } = string.Empty;
}

/// <summary>
/// <see cref="DentologyDbContext"/> plus a test entity, on an in-memory SQLite database.
/// The connection stays open for the lifetime of the context so the database survives.
/// </summary>
internal sealed class TestDbContext : DentologyDbContext
{
    private readonly SqliteConnection _connection;

    private TestDbContext(SqliteConnection connection)
        : base(new DbContextOptionsBuilder<TestDbContext>().UseSqlite(connection).Options)
    {
        _connection = connection;
    }

    public DbSet<TestEntity> TestEntities => Set<TestEntity>();

    public static TestDbContext Create()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var context = new TestDbContext(connection);
        context.Database.EnsureCreated();
        return context;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TestEntity>();
        base.OnModelCreating(modelBuilder);
    }

    public override void Dispose()
    {
        base.Dispose();
        _connection.Dispose();
    }
}
