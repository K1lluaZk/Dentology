using System.Net;

namespace Dentology.API.IntegrationTests;

public class FreshDatabaseStartupTests
{
    [Fact]
    public async Task Startup_WithoutDatabaseFile_CreatesItAndReportsHealthy()
    {
        using var factory = new FileDatabaseApiFactory();
        Assert.False(File.Exists(factory.DatabasePath));

        using var client = factory.CreateClient();
        var response = await client.GetAsync("/health");

        Assert.True(File.Exists(factory.DatabasePath));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }
}
