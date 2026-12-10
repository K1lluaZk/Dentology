using Microsoft.Data.Sqlite;

namespace Dentology.API.IntegrationTests;

/// <summary>
/// Runs the API against a SQLite file that does not exist yet, like a fresh clone or a CI runner.
/// </summary>
public sealed class FileDatabaseApiFactory : DentologyApiFactory
{
    public string DatabasePath { get; } = Path.Combine(Path.GetTempPath(), $"dentology-tests-{Guid.NewGuid():N}.db");

    protected override string ConnectionString => $"Data Source={DatabasePath}";

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        SqliteConnection.ClearAllPools();
        File.Delete(DatabasePath);
    }
}
