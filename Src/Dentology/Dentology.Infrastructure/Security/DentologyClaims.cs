namespace Dentology.Infrastructure.Security;

/// <summary>Claim types in the access token (short JWT names, no inbound mapping).</summary>
public static class DentologyClaims
{
    public const string UserId = "sub";
    public const string ClinicId = "clinic_id";
    public const string Name = "name";
    public const string Email = "email";
    public const string Role = "role";
}
