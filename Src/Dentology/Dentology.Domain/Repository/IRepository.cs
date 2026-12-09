using Dentology.Domain.Core;

namespace Dentology.Domain.Repository;

/// <summary>
/// Generic repository contract. Implementations never call SaveChanges:
/// only the unit of work commits (see work plan §5.3).
/// </summary>
public interface IRepository<T>
    where T : BaseEntity
{
    Task<T?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<T>> GetAllAsync(CancellationToken cancellationToken = default);

    Task AddAsync(T entity, CancellationToken cancellationToken = default);

    void Update(T entity);

    /// <summary>Soft delete.</summary>
    void Remove(T entity);
}
