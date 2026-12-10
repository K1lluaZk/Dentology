using Dentology.Domain.Core;

namespace Dentology.Persistence.Context;

/// <summary>No signed-in user: used at startup, in seeding and by design-time tools.</summary>
public sealed class AnonymousUserContext : ICurrentUserContext
{
    public static readonly AnonymousUserContext Instance = new();

    public Guid? UserId => null;

    public Guid? ClinicId => null;
}
