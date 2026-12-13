using System.Security.Claims;
using Dentology.Contracts.Auth;

namespace Dentology.Client.Layout;

/// <summary>One entry of the side menu. <see cref="Roles"/> empty = visible to everyone.</summary>
/// <param name="ResourceKey">Key of the Spanish label in SharedResource.</param>
/// <param name="Href">Route, relative to the app base.</param>
/// <param name="Icon">Name understood by the Icon component.</param>
/// <param name="Roles">Roles that see the entry.</param>
public sealed record NavItem(string ResourceKey, string Href, string Icon, IReadOnlyList<string> Roles);

/// <summary>
/// The side menu, filtered by role (work plan §12, docs/decisions.md "Menu by role").
/// </summary>
public static class NavigationItems
{
    private static readonly string[] Everyone = [Roles.Admin, Roles.Dentist, Roles.Receptionist, Roles.Assistant];

    public static readonly IReadOnlyList<NavItem> All =
    [
        new("Nav_Home", "", "home", []),
        new("Nav_Schedule", "agenda", "calendar", Everyone),
        new("Nav_WaitingRoom", "sala-de-espera", "clock", Everyone),
        new("Nav_Treatment", "atencion", "stethoscope", [Roles.Admin, Roles.Dentist, Roles.Assistant]),
        new("Nav_Patients", "pacientes", "users", Everyone),
        new("Nav_CashRegister", "caja", "wallet", [Roles.Admin, Roles.Receptionist]),
        new("Nav_Settings", "configuracion", "settings", [Roles.Admin]),
        new("Nav_Admin", "administracion", "shield", [Roles.Admin]),
    ];

    public static IReadOnlyList<NavItem> For(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return [.. All.Where(item => item.Roles.Count == 0 || item.Roles.Any(user.IsInRole))];
    }

    /// <summary>The role shown in the menu footer, or null for an anonymous user.</summary>
    public static string? DisplayRole(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return Roles.All.FirstOrDefault(user.IsInRole);
    }
}
