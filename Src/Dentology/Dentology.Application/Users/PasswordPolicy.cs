using Dentology.Infrastructure.Exceptions;

namespace Dentology.Application.Users;

/// <summary>Minimum password rule: 8+ characters with at least one letter and one digit.</summary>
public static class PasswordPolicy
{
    public const int MinimumLength = 8;
    public const string WeakPasswordCode = "weak_password";

    public static bool IsValid(string? password)
        => password is { Length: >= MinimumLength }
            && password.Any(char.IsLetter)
            && password.Any(char.IsDigit);

    public static void EnsureValid(string? password)
    {
        if (!IsValid(password))
        {
            throw new BusinessRuleException(
                WeakPasswordCode,
                $"The password needs at least {MinimumLength} characters, with letters and digits.");
        }
    }
}
