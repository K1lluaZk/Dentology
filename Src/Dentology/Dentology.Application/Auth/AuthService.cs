using Dentology.Application.Common;
using Dentology.Contracts.Dtos.Auth;
using Dentology.Domain.Core;
using Dentology.Domain.Identity;
using Dentology.Domain.Repository;
using Dentology.Infrastructure.Exceptions;
using Dentology.Infrastructure.Security;
using Microsoft.Extensions.Options;

namespace Dentology.Application.Auth;

/// <summary>A session plus the refresh token the API puts in the httpOnly cookie.</summary>
public sealed record AuthSession(SessionResponse Response, string RefreshToken, DateTime RefreshTokenExpiresAt, bool IsPersistent);

public interface IAuthService
{
    Task<AuthSession> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    /// <summary>Exchanges a refresh token for a new session and rotates the refresh token.</summary>
    Task<AuthSession> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default);

    /// <summary>Revokes the refresh token. Unknown or already revoked tokens are ignored.</summary>
    Task LogoutAsync(string? refreshToken, CancellationToken cancellationToken = default);

    Task<CurrentUserDto> GetCurrentUserAsync(CancellationToken cancellationToken = default);
}

public sealed class AuthService(
    IUserRepository users,
    IClinicRepository clinics,
    IRefreshTokenRepository refreshTokens,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    ITokenService tokenService,
    ICurrentUserContext currentUser,
    IOptions<JwtOptions> jwtOptions,
    TimeProvider timeProvider) : IAuthService
{
    /// <summary>Lockout rule (docs/decisions.md, Login): 5 failed attempts lock the account 15 minutes.</summary>
    public const int MaxFailedAttempts = 5;

    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    private readonly JwtOptions _jwt = jwtOptions.Value;

    public async Task<AuthSession> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = UtcNow();

        var user = await users.FindForSignInAsync(request.Email, cancellationToken).ConfigureAwait(false);
        if (user is null || !user.IsActive)
        {
            throw AuthenticationFailedException.WrongCredentials(remainingAttempts: null);
        }

        if (user.IsLockedOut(now))
        {
            throw AuthenticationFailedException.AccountLocked(user.LockoutEndsAt!.Value);
        }

        if (!passwordHasher.Verify(user, request.Password))
        {
            var remaining = user.RegisterFailedSignIn(now, MaxFailedAttempts, LockoutDuration);
            await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
            throw remaining == 0
                ? AuthenticationFailedException.AccountLocked(user.LockoutEndsAt!.Value)
                : AuthenticationFailedException.WrongCredentials(remaining);
        }

        user.RegisterSuccessfulSignIn();
        return await StartSessionAsync(user, request.RememberMe, now, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AuthSession> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            throw AuthenticationFailedException.RefreshRejected();
        }

        var now = UtcNow();
        var stored = await refreshTokens.FindByHashAsync(tokenService.HashRefreshToken(refreshToken), cancellationToken)
            .ConfigureAwait(false);

        if (stored is null || !stored.IsActive(now) || stored.User is not { IsActive: true } user || user.IsLockedOut(now))
        {
            throw AuthenticationFailedException.RefreshRejected();
        }

        var session = await StartSessionAsync(user, stored.IsPersistent, now, cancellationToken, replacing: stored)
            .ConfigureAwait(false);
        return session;
    }

    public async Task LogoutAsync(string? refreshToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var stored = await refreshTokens.FindByHashAsync(tokenService.HashRefreshToken(refreshToken), cancellationToken)
            .ConfigureAwait(false);
        if (stored is null || stored.RevokedAt is not null)
        {
            return;
        }

        stored.Revoke(UtcNow());
        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<CurrentUserDto> GetCurrentUserAsync(CancellationToken cancellationToken = default)
    {
        var userId = currentUser.RequireUserId();
        var user = await users.GetByIdAsync(userId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(nameof(User), userId);
        var clinicName = await clinics.GetNameForSignInAsync(user.ClinicId, cancellationToken).ConfigureAwait(false);
        return user.ToCurrentUserDto(clinicName ?? string.Empty);
    }

    private async Task<AuthSession> StartSessionAsync(
        User user,
        bool isPersistent,
        DateTime now,
        CancellationToken cancellationToken,
        RefreshToken? replacing = null)
    {
        var lifetime = isPersistent ? _jwt.PersistentRefreshTokenLifetime : _jwt.SessionRefreshTokenLifetime;
        var (token, hash) = tokenService.CreateRefreshToken();
        var refresh = new RefreshToken(user.Id, hash, now + lifetime, isPersistent) { ClinicId = user.ClinicId };
        await refreshTokens.AddAsync(refresh, cancellationToken).ConfigureAwait(false);
        replacing?.Revoke(now, refresh.Id);

        await unitOfWork.CompleteAsync(cancellationToken).ConfigureAwait(false);

        var clinicName = await clinics.GetNameForSignInAsync(user.ClinicId, cancellationToken).ConfigureAwait(false);
        var access = tokenService.CreateAccessToken(user);
        var response = new SessionResponse(access.Value, access.ExpiresAt, user.ToCurrentUserDto(clinicName ?? string.Empty));
        return new AuthSession(response, token, refresh.ExpiresAt, isPersistent);
    }

    private DateTime UtcNow() => timeProvider.GetUtcNow().UtcDateTime;
}
