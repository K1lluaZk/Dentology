namespace Dentology.Contracts.Dtos.Auth;

/// <summary>
/// Returned by login and refresh. The access token lives in memory in the client;
/// the refresh token travels only in the httpOnly cookie, never in this body.
/// </summary>
public sealed record SessionResponse(string AccessToken, DateTime AccessTokenExpiresAt, CurrentUserDto User);

public sealed record CurrentUserDto(
    Guid Id,
    string Email,
    string FullName,
    string Role,
    Guid ClinicId,
    string ClinicName,
    Guid? BranchId);
