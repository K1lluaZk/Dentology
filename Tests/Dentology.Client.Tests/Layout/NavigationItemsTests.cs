using System.Security.Claims;
using Dentology.Client.Layout;
using Dentology.Contracts.Auth;

namespace Dentology.Client.Tests.Layout;

public class NavigationItemsTests
{
    private static ClaimsPrincipal UserInRole(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.Name, "test"), new Claim(ClaimTypes.Role, role)], "test"));

    private static ClaimsPrincipal Anonymous => new(new ClaimsIdentity());

    private static List<string> KeysFor(ClaimsPrincipal user) =>
        [.. NavigationItems.For(user).Select(item => item.ResourceKey)];

    [Fact]
    public void Anonymous_SeesOnlyHome()
    {
        Assert.Equal(["Nav_Home"], KeysFor(Anonymous));
    }

    [Fact]
    public void Receptionist_SeesCashRegister_ButNotTreatmentOrSettings()
    {
        var keys = KeysFor(UserInRole(Roles.Receptionist));

        Assert.Equal(["Nav_Home", "Nav_Schedule", "Nav_WaitingRoom", "Nav_Patients", "Nav_CashRegister"], keys);
    }

    [Fact]
    public void Dentist_SeesTreatment_ButNotCashRegister()
    {
        var keys = KeysFor(UserInRole(Roles.Dentist));

        Assert.Equal(["Nav_Home", "Nav_Schedule", "Nav_WaitingRoom", "Nav_Treatment", "Nav_Patients"], keys);
    }

    [Fact]
    public void Assistant_SeesTreatment_ButNotCashRegister()
    {
        var keys = KeysFor(UserInRole(Roles.Assistant));

        Assert.Contains("Nav_Treatment", keys);
        Assert.DoesNotContain("Nav_CashRegister", keys);
    }

    [Fact]
    public void Admin_SeesEverything_AndTheAdministrationView()
    {
        var keys = KeysFor(UserInRole(Roles.Admin));

        Assert.Equal(NavigationItems.All.Select(item => item.ResourceKey), keys);
        Assert.Contains("Nav_Admin", keys);
    }

    [Fact]
    public void OnlyTheAdmin_SeesTheAdministrationView()
    {
        Assert.All([Roles.Dentist, Roles.Receptionist, Roles.Assistant], role => Assert.DoesNotContain("Nav_Admin", KeysFor(UserInRole(role))));
    }

    [Fact]
    public void DisplayRole_IsNullForAnonymous_AndTheRoleOtherwise()
    {
        Assert.Null(NavigationItems.DisplayRole(Anonymous));
        Assert.Equal(Roles.Dentist, NavigationItems.DisplayRole(UserInRole(Roles.Dentist)));
    }

    [Fact]
    public void EveryItem_HasASpanishLabel()
    {
        var resx = System.Xml.Linq.XDocument.Load(Path.Combine(AppContext.BaseDirectory, "SharedResource.es.resx"));
        var keys = resx.Root!.Elements("data").Select(e => (string)e.Attribute("name")!).ToHashSet();

        Assert.All(NavigationItems.All, item => Assert.Contains(item.ResourceKey, keys));
        Assert.All(Roles.All, role => Assert.Contains($"Role_{role}", keys));
    }
}
