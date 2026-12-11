namespace Dentology.Infrastructure.Security;

/// <summary>Settings of the "Jwt" configuration section.</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "Dentology";

    public string Audience { get; set; } = "Dentology";

    /// <summary>
    /// HMAC-SHA256 key, at least 32 bytes, from User Secrets or the environment, never from code.
    /// In Development an empty key is replaced at startup by a random one (sessions end on restart).
    /// </summary>
    public string SigningKey { get; set; } = string.Empty;

    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Refresh token lifetime without "keep me signed in".</summary>
    public TimeSpan SessionRefreshTokenLifetime { get; set; } = TimeSpan.FromHours(12);

    /// <summary>Refresh token lifetime with "keep me signed in".</summary>
    public TimeSpan PersistentRefreshTokenLifetime { get; set; } = TimeSpan.FromDays(14);
}
