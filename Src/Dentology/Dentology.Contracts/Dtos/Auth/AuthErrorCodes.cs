namespace Dentology.Contracts.Dtos.Auth;

/// <summary>Values of the ProblemDetails <c>code</c> field on a failed sign-in or refresh.</summary>
public static class AuthErrorCodes
{
    /// <summary>Wrong email or password. Extension <c>remainingAttempts</c>: attempts left, or null.</summary>
    public const string InvalidCredentials = "invalid_credentials";

    /// <summary>Too many failures. Extension <c>lockedUntil</c>: UTC time the lock ends.</summary>
    public const string LockedOut = "locked_out";

    public const string InvalidRefreshToken = "invalid_refresh_token";
}
