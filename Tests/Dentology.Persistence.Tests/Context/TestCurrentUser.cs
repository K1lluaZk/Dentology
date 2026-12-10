using Dentology.Domain.Core;

namespace Dentology.Persistence.Tests.Context;

/// <summary>A current user the test can change between operations.</summary>
internal sealed class TestCurrentUser : ICurrentUserContext
{
    public Guid? UserId { get; set; }

    public Guid? ClinicId { get; set; }
}
