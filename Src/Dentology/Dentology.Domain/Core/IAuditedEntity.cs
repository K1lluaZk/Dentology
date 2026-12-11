namespace Dentology.Domain.Core;

/// <summary>
/// Marks an entity whose changes are written to <see cref="Auditing.AuditLog"/>
/// (clinical, financial and security-relevant data, work plan §5.3).
/// </summary>
#pragma warning disable CA1040 // Marker interface on purpose: the audit interceptor looks for it.
public interface IAuditedEntity;
#pragma warning restore CA1040
