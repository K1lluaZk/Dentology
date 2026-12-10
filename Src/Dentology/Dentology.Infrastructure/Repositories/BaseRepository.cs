using Dentology.Domain.Core;
using Dentology.Domain.Repository;
using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Infrastructure.Repositories;

/// <summary>
/// EF Core repository. Queries go through the tenant and soft-delete filters.
/// Never saves: <see cref="IUnitOfWork"/> commits.
/// </summary>
public class BaseRepository<T>(DentologyDbContext context) : IRepository<T>
    where T : BaseEntity
{
    protected DentologyDbContext Context { get; } = context ?? throw new ArgumentNullException(nameof(context));

    protected DbSet<T> Set => Context.Set<T>();

    public virtual Task<T?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => Set.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public virtual async Task<IReadOnlyList<T>> GetAllAsync(CancellationToken cancellationToken = default)
        => await Set.ToListAsync(cancellationToken).ConfigureAwait(false);

    public virtual async Task AddAsync(T entity, CancellationToken cancellationToken = default)
        => await Set.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public virtual void Update(T entity) => Set.Update(entity);

    /// <summary>Soft delete: the audit interceptor turns the delete into <c>IsDeleted = true</c>.</summary>
    public virtual void Remove(T entity) => Set.Remove(entity);
}
