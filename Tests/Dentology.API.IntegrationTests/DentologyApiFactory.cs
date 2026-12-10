using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Dentology.API.IntegrationTests;

/// <summary>
/// Runs the API against a private in-memory SQLite database, so tests never touch
/// the developer's dentology.db file.
/// </summary>
public class DentologyApiFactory : WebApplicationFactory<Program>
{
    protected virtual string ConnectionString { get; } =
        $"Data Source=file:tests-{Guid.NewGuid():N}?mode=memory&cache=shared";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Dentology", ConnectionString);
    }
}
