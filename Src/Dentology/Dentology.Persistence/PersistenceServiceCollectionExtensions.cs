using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    /// <summary>Registers <see cref="DentologyDbContext"/> on a SQLite database.</summary>
    public static IServiceCollection AddPersistence(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<DentologyDbContext>(options => options.UseSqlite(
            connectionString,
            sqlite => sqlite.MigrationsAssembly(typeof(DentologyDbContext).Assembly.GetName().Name)));

        return services;
    }
}
