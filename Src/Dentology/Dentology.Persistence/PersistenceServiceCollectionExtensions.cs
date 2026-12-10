using Dentology.Domain.Core;
using Dentology.Persistence.Context;
using Dentology.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Dentology.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="DentologyDbContext"/> on a SQLite database, with the audit interceptor.
    /// The host registers its own <see cref="ICurrentUserContext"/> (the API reads it from the JWT);
    /// without one, the context is anonymous.
    /// </summary>
    public static IServiceCollection AddPersistence(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<ICurrentUserContext>(_ => AnonymousUserContext.Instance);
        services.AddScoped<AuditSaveChangesInterceptor>();

        services.AddDbContext<DentologyDbContext>((provider, options) => options
            .UseSqlite(
                connectionString,
                sqlite => sqlite.MigrationsAssembly(typeof(DentologyDbContext).Assembly.GetName().Name))
            .AddInterceptors(provider.GetRequiredService<AuditSaveChangesInterceptor>()));

        return services;
    }
}
