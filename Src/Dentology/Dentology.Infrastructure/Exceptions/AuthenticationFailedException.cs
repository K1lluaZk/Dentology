namespace Dentology.Infrastructure.Exceptions;

/// <summary>401 on sign-in or refresh. Never says whether the email exists, except through the attempt count.</summary>
public sealed class AuthenticationFailedException : DentologyException
{
    public const string InvalidCredentials = "invalid_credentials";
    public const string LockedOut = "locked_out";
    public const string InvalidRefreshToken = "invalid_refresh_token";

    private AuthenticationFailedException(string code, string message, Dictionary<string, object?> extensions)
        : base(code, message)
    {
        Extensions = extensions;
    }

    public override int StatusCode => 401;

    public override IReadOnlyDictionary<string, object?> Extensions { get; }

    public static AuthenticationFailedException WrongCredentials(int? remainingAttempts) => new(
        InvalidCredentials,
        "Email or password is incorrect.",
        new() { ["remainingAttempts"] = remainingAttempts });

    public static AuthenticationFailedException AccountLocked(DateTime lockedUntil) => new(
        LockedOut,
        "The account is locked after too many failed attempts.",
        new() { ["lockedUntil"] = lockedUntil });

    public static AuthenticationFailedException RefreshRejected() => new(
        InvalidRefreshToken,
        "The session expired. Sign in again.",
        []);
}
