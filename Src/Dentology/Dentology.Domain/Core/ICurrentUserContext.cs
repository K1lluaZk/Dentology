namespace Dentology.Domain.Core;

/// <summary>
/// Who is making the current request. The API fills it from the JWT; outside a request
/// (startup, seeding) both values are null and the tenant filter hides every row.
/// </summary>
public interface ICurrentUserContext
{
    Guid? UserId { get; }

    /// <summary>Tenant of the current user. Null = no tenant: tenant-filtered queries return nothing.</summary>
    Guid? ClinicId { get; }
}
