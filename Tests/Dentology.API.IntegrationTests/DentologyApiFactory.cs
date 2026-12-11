using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;

namespace Dentology.API.IntegrationTests;

/// <summary>
/// Runs the API against a private in-memory SQLite database, so tests never touch
/// the developer's dentology.db file. One connection stays open so the database lives as long as the factory.
/// </summary>
public class DentologyApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection? _keepAlive;

    public DentologyApiFactory()
    {
        if (ConnectionString.Contains("mode=memory", StringComparison.Ordinal))
        {
            _keepAlive = new SqliteConnection(ConnectionString);
            _keepAlive.Open();
        }
    }

    protected virtual string ConnectionString { get; } =
        $"Data Source=file:tests-{Guid.NewGuid():N}?mode=memory&cache=shared";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Dentology", ConnectionString);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _keepAlive?.Dispose();
        }
    }
}
