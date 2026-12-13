namespace Dentology.Domain.Clinical;

/// <summary>Odontogram versions of the current clinic's patients. Never saves.</summary>
public interface IOdontogramRepository
{
    /// <summary>The newest version, or null when nothing was charted yet.</summary>
    Task<OdontogramVersion?> GetCurrentAsync(Guid patientId, CancellationToken cancellationToken = default);

    Task<OdontogramVersion?> GetVersionAsync(Guid patientId, int number, CancellationToken cancellationToken = default);

    /// <summary>Every version with its marks, newest first.</summary>
    Task<IReadOnlyList<OdontogramVersion>> GetVersionsAsync(Guid patientId, CancellationToken cancellationToken = default);

    Task AddAsync(OdontogramVersion version, CancellationToken cancellationToken = default);
}
