using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace Dentology.Persistence;

public static class DatabaseInitializer
{
    /// <summary>
    /// Creates the database if it does not exist yet (an empty SQLite file, no tables)
    /// and applies pending migrations.
    /// </summary>
    /// <remarks>
    /// Migrations run only when at least one exists: EF Core 11 throws
    /// <c>MigrationsNotFound</c> otherwise. The database is created explicitly because,
    /// without migrations, nothing else would create it and the health check would fail.
    /// </remarks>
    public static async Task InitializeAsync(this DatabaseFacade database, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(database);

        var creator = database.GetService<IRelationalDatabaseCreator>();
        if (!await creator.ExistsAsync(cancellationToken).ConfigureAwait(false))
        {
            await creator.CreateAsync(cancellationToken).ConfigureAwait(false);
        }

        if (database.GetMigrations().Any())
        {
            await database.MigrateAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
