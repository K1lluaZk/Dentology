using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;
using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Infrastructure.Repositories;

public sealed class UnitOfWork(DentologyDbContext context) : IUnitOfWork
{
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
    }
}
