using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;
using Dentology.Persistence.Context;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Infrastructure.Repositories;

public sealed class UnitOfWork(DentologyDbContext context) : IUnitOfWork
{
    /// <summary>SQLITE_CONSTRAINT: a unique index or constraint rejected the row.</summary>
    private const int UniqueOrCheckConstraintFailed = 19;

    public async Task<int> CompleteAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConflictException("The record was changed by someone else. Reload and try again.", exception);
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqliteException { SqliteErrorCode: UniqueOrCheckConstraintFailed })
        {
            // Two requests raced past a uniqueness check (record number, cédula, email).
            throw new ConflictException("The record clashes with existing data. Try again.", exception);
        }
    }
}
