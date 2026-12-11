using Dentology.Persistence.Context;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Persistence.Tests.Context;

public sealed class DatabaseInitializerTests : IDisposable
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"dentology-init-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task InitializeAsync_WhenFileIsMissing_CreatesDatabase()
    {
        using var context = CreateContext();

        await context.Database.InitializeAsync();

        Assert.True(File.Exists(_databasePath));
        Assert.True(await context.Database.CanConnectAsync());
    }

    [Fact]
    public async Task InitializeAsync_WhenDatabaseExists_DoesNothing()
    {
        using var context = CreateContext();
        await context.Database.InitializeAsync();

        await context.Database.InitializeAsync();

        Assert.True(await context.Database.CanConnectAsync());
    }

    [Fact]
    public async Task InitializeAsync_AppliesMigrations()
    {
        using var context = CreateContext();

        await context.Database.InitializeAsync();

        Assert.Empty(await context.Database.GetPendingMigrationsAsync());
        Assert.Equal(0, await context.Clinics.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public void Migrations_MatchTheModel()
    {
        // Fails when an entity or configuration changed without `dotnet ef migrations add`.
        using var context = CreateContext();

        Assert.False(context.Database.HasPendingModelChanges());
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(_databasePath);
    }

    private DentologyDbContext CreateContext() => new(
        new DbContextOptionsBuilder<DentologyDbContext>().UseSqlite($"Data Source={_databasePath}").Options,
        AnonymousUserContext.Instance);
}
