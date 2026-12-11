using Dentology.Domain.Identity;

namespace Dentology.Domain.Tests.Identity;

public class RefreshTokenTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 15, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void IsActive_UntilItExpires()
    {
        var token = new RefreshToken(Guid.NewGuid(), "hash", Now.AddHours(1), isPersistent: false);

        Assert.True(token.IsActive(Now));
        Assert.False(token.IsActive(Now.AddHours(1)));
    }

    [Fact]
    public void Revoke_DeactivatesAndRecordsTheReplacement()
    {
        var token = new RefreshToken(Guid.NewGuid(), "hash", Now.AddHours(1), isPersistent: true);
        var replacement = Guid.NewGuid();

        token.Revoke(Now, replacement);
        token.Revoke(Now.AddMinutes(5));

        Assert.False(token.IsActive(Now));
        Assert.Equal(Now, token.RevokedAt);
        Assert.Equal(replacement, token.ReplacedByTokenId);
    }

    [Fact]
    public void Clinic_IsItsOwnTenant()
    {
        var clinic = new Clinic("Clínica");

        Assert.Equal(clinic.Id, clinic.ClinicId);
    }
}
