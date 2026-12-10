namespace Dentology.Domain.Identity;

/// <summary>Fixed roles of work plan §12. Names match <c>Dentology.Contracts.Auth.Roles</c>.</summary>
public enum UserRole
{
    Admin,
    Dentist,
    Receptionist,
    Assistant,
}
