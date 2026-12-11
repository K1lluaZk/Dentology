namespace Dentology.Contracts.Auth;

/// <summary>
/// Role names shared by the API (JWT role claims, authorization policies) and the client (menus).
/// Permissions per role: work plan §12.
/// </summary>
public static class Roles
{
    public const string Admin = "Admin";
    public const string Dentist = "Dentist";
    public const string Receptionist = "Receptionist";
    public const string Assistant = "Assistant";

    /// <summary>Every role, in the order used to pick the one shown in the UI.</summary>
    public static readonly IReadOnlyList<string> All = [Admin, Dentist, Receptionist, Assistant];
}
