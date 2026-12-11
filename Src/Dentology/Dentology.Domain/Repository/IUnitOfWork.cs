namespace Dentology.Domain.Repository;

/// <summary>The only place that commits changes (work plan §5.3).</summary>
public interface IUnitOfWork
{
    Task<int> CompleteAsync(CancellationToken cancellationToken = default);
}
