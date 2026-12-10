namespace Dentology.Client.Shared.Auth;

public enum SignInError
{
    None,
    InvalidCredentials,
    LockedOut,
    Network,
    Unexpected,
}

/// <summary>Outcome of a sign-in attempt, ready for the login screen to show.</summary>
public sealed record SignInResult(SignInError Error, int? RemainingAttempts = null, DateTime? LockedUntil = null)
{
    public static readonly SignInResult Success = new(SignInError.None);

    public bool Succeeded => Error == SignInError.None;
}
