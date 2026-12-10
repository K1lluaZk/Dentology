using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Dentology.Persistence.Context;

/// <summary>Used only by <c>dotnet ef</c> (migrations), so it does not start the API.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<DentologyDbContext>
{
    public DentologyDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<DentologyDbContext>()
            .UseSqlite("Data Source=dentology.db")
            .Options;
        return new DentologyDbContext(options, AnonymousUserContext.Instance);
    }
}
