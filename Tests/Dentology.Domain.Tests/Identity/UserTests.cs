using Dentology.Domain.Identity;

namespace Dentology.Domain.Tests.Identity;

public class UserTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 15, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Lockout = TimeSpan.FromMinutes(15);

    [Fact]
    public void Constructor_NormalizesEmail_AndStartsActive()
    {
        var user = new User("  Laura.Pena@Clinica.do ", "Laura Peña", UserRole.Receptionist);

        Assert.Equal("Laura.Pena@Clinica.do", user.Email);
        Assert.Equal("LAURA.PENA@CLINICA.DO", user.NormalizedEmail);
        Assert.True(user.IsActive);
    }

    [Fact]
    public void RegisterFailedSignIn_CountsDownRemainingAttempts()
    {
        var user = new User("a@b.do", "A", UserRole.Dentist);

        Assert.Equal(4, user.RegisterFailedSignIn(Now, 5, Lockout));
        Assert.Equal(3, user.RegisterFailedSignIn(Now, 5, Lockout));
        Assert.False(user.IsLockedOut(Now));
    }

    [Fact]
    public void RegisterFailedSignIn_LocksAtTheLimit_ForTheLockoutDuration()
    {
        var user = new User("a@b.do", "A", UserRole.Dentist);

        for (var i = 0; i < 4; i++)
        {
            user.RegisterFailedSignIn(Now, 5, Lockout);
        }

        Assert.Equal(0, user.RegisterFailedSignIn(Now, 5, Lockout));
        Assert.True(user.IsLockedOut(Now));
        Assert.True(user.IsLockedOut(Now + Lockout - TimeSpan.FromSeconds(1)));
        Assert.False(user.IsLockedOut(Now + Lockout));
        Assert.Equal(0, user.AccessFailedCount);
    }

    [Fact]
    public void RegisterSuccessfulSignIn_ClearsFailuresAndLockout()
    {
        var user = new User("a@b.do", "A", UserRole.Dentist);
        user.RegisterFailedSignIn(Now, 1, Lockout);

        user.RegisterSuccessfulSignIn();

        Assert.False(user.IsLockedOut(Now));
        Assert.Equal(0, user.AccessFailedCount);
    }

    [Fact]
    public void RegisterFailedSignIn_RejectsLocalTime()
    {
        var user = new User("a@b.do", "A", UserRole.Dentist);

        Assert.Throws<ArgumentException>(() => user.RegisterFailedSignIn(DateTime.Now, 5, Lockout));
    }

    [Fact]
    public void Update_RejectsUnknownRole()
    {
        var user = new User("a@b.do", "A", UserRole.Dentist);

        Assert.Throws<ArgumentOutOfRangeException>(() => user.Update("A", (UserRole)99, null, true));
    }
}
