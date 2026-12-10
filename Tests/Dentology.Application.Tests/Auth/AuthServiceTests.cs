using Dentology.Application.Auth;
using Dentology.Contracts.Dtos.Auth;
using Dentology.Domain.Core;
using Dentology.Domain.Identity;
using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;
using Dentology.Infrastructure.Security;
using Microsoft.Extensions.Options;
using Moq;

namespace Dentology.Application.Tests.Auth;

public class AuthServiceTests
{
    private const string Password = "Correcta123";

    private readonly TestTimeProvider _time = new(new DateTimeOffset(2026, 12, 10, 15, 0, 0, TimeSpan.Zero));
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IClinicRepository> _clinics = new();
    private readonly Mock<IRefreshTokenRepository> _refreshTokens = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ICurrentUserContext> _currentUser = new();
    private readonly IdentityPasswordHasher _hasher = new();
    private readonly JwtOptions _jwt = new() { SigningKey = new string('k', 48) };
    private readonly List<RefreshToken> _addedTokens = [];
    private readonly User _user;

    public AuthServiceTests()
    {
        _user = new User("laura@clinica.do", "Laura Peña", UserRole.Receptionist) { ClinicId = Guid.NewGuid() };
        _user.SetPasswordHash(_hasher.Hash(_user, Password));
        _users.Setup(u => u.FindForSignInAsync("laura@clinica.do", It.IsAny<CancellationToken>())).ReturnsAsync(_user);
        _clinics.Setup(c => c.GetNameForSignInAsync(_user.ClinicId, It.IsAny<CancellationToken>())).ReturnsAsync("Clínica Demo");
        _refreshTokens.Setup(r => r.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()))
            .Callback<RefreshToken, CancellationToken>((token, _) => _addedTokens.Add(token))
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task Login_WithRightPassword_ReturnsSessionAndStoresHashedRefreshToken()
    {
        var session = await CreateService().LoginAsync(Request(Password, rememberMe: true));

        Assert.False(string.IsNullOrEmpty(session.Response.AccessToken));
        Assert.Equal("Receptionist", session.Response.User.Role);
        Assert.Equal("Clínica Demo", session.Response.User.ClinicName);
        Assert.True(session.IsPersistent);
        Assert.Equal(_time.GetUtcNow().UtcDateTime + _jwt.PersistentRefreshTokenLifetime, session.RefreshTokenExpiresAt);

        var stored = Assert.Single(_addedTokens);
        Assert.NotEqual(session.RefreshToken, stored.TokenHash);
        Assert.Equal(new JwtTokenService(Options.Create(_jwt), _time).HashRefreshToken(session.RefreshToken), stored.TokenHash);
        Assert.Equal(_user.ClinicId, stored.ClinicId);
        _unitOfWork.Verify(u => u.CompleteAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Login_WithoutRememberMe_UsesTheShortSessionLifetime()
    {
        var session = await CreateService().LoginAsync(Request(Password, rememberMe: false));

        Assert.False(session.IsPersistent);
        Assert.Equal(_time.GetUtcNow().UtcDateTime + _jwt.SessionRefreshTokenLifetime, session.RefreshTokenExpiresAt);
    }

    [Fact]
    public async Task Login_WithWrongPassword_ReportsRemainingAttempts()
    {
        var error = await Assert.ThrowsAsync<AuthenticationFailedException>(
            () => CreateService().LoginAsync(Request("Incorrecta1")));

        Assert.Equal(AuthErrorCodes.InvalidCredentials, error.Code);
        Assert.Equal(4, error.Extensions["remainingAttempts"]);
        _unitOfWork.Verify(u => u.CompleteAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Login_FifthWrongPassword_LocksTheAccountFor15Minutes()
    {
        var service = CreateService();
        for (var i = 0; i < AuthService.MaxFailedAttempts - 1; i++)
        {
            await Assert.ThrowsAsync<AuthenticationFailedException>(() => service.LoginAsync(Request("Incorrecta1")));
        }

        var error = await Assert.ThrowsAsync<AuthenticationFailedException>(() => service.LoginAsync(Request("Incorrecta1")));

        Assert.Equal(AuthErrorCodes.LockedOut, error.Code);
        Assert.Equal(_time.GetUtcNow().UtcDateTime.AddMinutes(15), error.Extensions["lockedUntil"]);
    }

    [Fact]
    public async Task Login_WhileLocked_RejectsEvenTheRightPassword_UntilTheLockEnds()
    {
        _user.RegisterFailedSignIn(_time.GetUtcNow().UtcDateTime, 1, AuthService.LockoutDuration);
        var service = CreateService();

        var error = await Assert.ThrowsAsync<AuthenticationFailedException>(() => service.LoginAsync(Request(Password)));
        Assert.Equal(AuthErrorCodes.LockedOut, error.Code);

        _time.Advance(AuthService.LockoutDuration);
        var session = await service.LoginAsync(Request(Password));
        Assert.NotNull(session.Response.AccessToken);
    }

    [Fact]
    public async Task Login_UnknownEmail_FailsWithoutAttemptCount()
    {
        var error = await Assert.ThrowsAsync<AuthenticationFailedException>(
            () => CreateService().LoginAsync(new LoginRequest { Email = "nadie@clinica.do", Password = Password }));

        Assert.Equal(AuthErrorCodes.InvalidCredentials, error.Code);
        Assert.Null(error.Extensions["remainingAttempts"]);
    }

    [Fact]
    public async Task Login_InactiveUser_Fails()
    {
        _user.Update(_user.FullName, _user.Role, null, isActive: false);

        await Assert.ThrowsAsync<AuthenticationFailedException>(() => CreateService().LoginAsync(Request(Password)));
    }

    [Fact]
    public async Task Refresh_RotatesTheToken()
    {
        var service = CreateService();
        var login = await service.LoginAsync(Request(Password, rememberMe: true));
        var original = Assert.Single(_addedTokens);
        SetupStoredToken(original);

        var refreshed = await service.RefreshAsync(login.RefreshToken);

        Assert.NotEqual(login.RefreshToken, refreshed.RefreshToken);
        Assert.True(refreshed.IsPersistent);
        Assert.NotNull(original.RevokedAt);
        Assert.Equal(_addedTokens[1].Id, original.ReplacedByTokenId);
    }

    [Fact]
    public async Task Refresh_WithRevokedToken_IsRejected()
    {
        var service = CreateService();
        var login = await service.LoginAsync(Request(Password));
        var original = Assert.Single(_addedTokens);
        SetupStoredToken(original);
        await service.RefreshAsync(login.RefreshToken);

        var error = await Assert.ThrowsAsync<AuthenticationFailedException>(() => service.RefreshAsync(login.RefreshToken));

        Assert.Equal(AuthErrorCodes.InvalidRefreshToken, error.Code);
    }

    [Fact]
    public async Task Refresh_WithExpiredToken_IsRejected()
    {
        var service = CreateService();
        var login = await service.LoginAsync(Request(Password));
        SetupStoredToken(Assert.Single(_addedTokens));

        _time.Advance(_jwt.SessionRefreshTokenLifetime);

        await Assert.ThrowsAsync<AuthenticationFailedException>(() => service.RefreshAsync(login.RefreshToken));
    }

    [Fact]
    public async Task Refresh_ForADeactivatedUser_IsRejected()
    {
        var service = CreateService();
        var login = await service.LoginAsync(Request(Password));
        SetupStoredToken(Assert.Single(_addedTokens));
        _user.Update(_user.FullName, _user.Role, null, isActive: false);

        await Assert.ThrowsAsync<AuthenticationFailedException>(() => service.RefreshAsync(login.RefreshToken));
    }

    [Fact]
    public async Task Logout_RevokesTheToken()
    {
        var service = CreateService();
        var login = await service.LoginAsync(Request(Password));
        var token = Assert.Single(_addedTokens);
        SetupStoredToken(token);

        await service.LogoutAsync(login.RefreshToken);

        Assert.NotNull(token.RevokedAt);
    }

    [Fact]
    public async Task Logout_WithoutToken_DoesNothing()
    {
        await CreateService().LogoutAsync(null);

        _unitOfWork.Verify(u => u.CompleteAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private static LoginRequest Request(string password, bool rememberMe = false)
        => new() { Email = "laura@clinica.do", Password = password, RememberMe = rememberMe };

    /// <summary>Makes the repository return <paramref name="token"/>, with its user, for its hash.</summary>
    private void SetupStoredToken(RefreshToken token)
    {
        typeof(RefreshToken).GetProperty(nameof(RefreshToken.User))!.SetValue(token, _user);
        _refreshTokens.Setup(r => r.FindByHashAsync(token.TokenHash, It.IsAny<CancellationToken>())).ReturnsAsync(token);
    }

    private AuthService CreateService() => new(
        _users.Object,
        _clinics.Object,
        _refreshTokens.Object,
        _unitOfWork.Object,
        _hasher,
        new JwtTokenService(Options.Create(_jwt), _time),
        _currentUser.Object,
        Options.Create(_jwt),
        _time);
}
