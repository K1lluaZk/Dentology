using Dentology.Domain.Core;

namespace Dentology.Domain.Identity;

/// <summary>A staff member who signs in. Belongs to one clinic; email is unique across all clinics.</summary>
public sealed class User : BaseEntity, IAuditedEntity
{
    private User()
    {
    }

    public User(string email, string fullName, UserRole role, Guid? branchId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        Email = email.Trim();
        NormalizedEmail = Normalize(email);
        Update(fullName, role, branchId, isActive: true);
    }

    public string Email { get; private set; } = string.Empty;

    /// <summary>Upper-case email used for lookups and the unique index.</summary>
    public string NormalizedEmail { get; private set; } = string.Empty;

    public string FullName { get; private set; } = string.Empty;

    public UserRole Role { get; private set; }

    /// <summary>Branch the user normally works at; null = any branch of the clinic.</summary>
    public Guid? BranchId { get; private set; }

    public bool IsActive { get; private set; }

    [AuditIgnore]
    public string PasswordHash { get; private set; } = string.Empty;

    [AuditIgnore]
    public int AccessFailedCount { get; private set; }

    [AuditIgnore]
    public DateTime? LockoutEndsAt { get; private set; }

    public static string Normalize(string email)
    {
        ArgumentNullException.ThrowIfNull(email);
        return email.Trim().ToUpperInvariant();
    }

    public void Update(string fullName, UserRole role, Guid? branchId, bool isActive)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullName);
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown role.");
        }

        FullName = fullName.Trim();
        Role = role;
        BranchId = branchId;
        IsActive = isActive;
    }

    public void SetPasswordHash(string passwordHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        PasswordHash = passwordHash;
    }

    public bool IsLockedOut(DateTime utcNow) => LockoutEndsAt is { } end && end > utcNow;

    /// <summary>
    /// Counts a wrong password. When the count reaches <paramref name="maxAttempts"/> the account
    /// locks for <paramref name="lockoutDuration"/> and the count starts again.
    /// </summary>
    /// <returns>Attempts left before the lockout (0 when it just locked).</returns>
    public int RegisterFailedSignIn(DateTime utcNow, int maxAttempts, TimeSpan lockoutDuration)
    {
        EnsureUtc(utcNow);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxAttempts, 1);

        AccessFailedCount++;
        if (AccessFailedCount < maxAttempts)
        {
            return maxAttempts - AccessFailedCount;
        }

        AccessFailedCount = 0;
        LockoutEndsAt = utcNow + lockoutDuration;
        return 0;
    }

    /// <summary>An admin lifts a lockout (with a new password).</summary>
    public void Unlock() => RegisterSuccessfulSignIn();

    public void RegisterSuccessfulSignIn()
    {
        AccessFailedCount = 0;
        LockoutEndsAt = null;
    }

    private static void EnsureUtc(DateTime value)
    {
        if (value.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be in UTC.", nameof(value));
        }
    }
}
