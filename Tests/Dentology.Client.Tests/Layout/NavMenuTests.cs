using Bunit;
using Dentology.Client.Layout;
using Dentology.Contracts.Auth;

namespace Dentology.Client.Tests.Layout;

public class NavMenuTests : SpanishTestContext
{
    [Fact]
    public void Anonymous_SeesOnlyHome_AndNoRoleBadge()
    {
        AddAuthorization();

        var cut = Render<NavMenu>();

        var links = cut.FindAll("a.nav-link").Select(a => a.TextContent.Trim()).ToList();
        Assert.Equal(["Inicio"], links);
        Assert.Empty(cut.FindAll(".role-badge"));
    }

    [Fact]
    public void Receptionist_SeesCaja_NotAtencion_AndRoleBadgeInSpanish()
    {
        AddAuthorization().SetAuthorized("Laura Peña").SetRoles(Roles.Receptionist);

        var cut = Render<NavMenu>();

        var nav = cut.Find("nav").TextContent;
        Assert.Contains("Caja", nav);
        Assert.DoesNotContain("Atención", nav);
        Assert.Equal("Rol: Recepción", cut.Find(".role-badge").TextContent.Trim());
    }

    [Fact]
    public void Dentist_SeesAtencion_NotCaja()
    {
        AddAuthorization().SetAuthorized("Valeria Méndez").SetRoles(Roles.Dentist);

        var cut = Render<NavMenu>();

        var nav = cut.Find("nav").TextContent;
        Assert.Contains("Atención", nav);
        Assert.DoesNotContain("Caja", nav);
    }

    [Fact]
    public void MenuToggle_OpensAndClosesTheMenuOnSmallScreens()
    {
        AddAuthorization();
        var cut = Render<NavMenu>();

        Assert.Contains("collapsed", cut.Find("nav").ClassList);
        Assert.Equal("false", cut.Find("button.menu-toggle").GetAttribute("aria-expanded"));

        cut.Find("button.menu-toggle").Click();

        Assert.DoesNotContain("collapsed", cut.Find("nav").ClassList);
        Assert.Equal("true", cut.Find("button.menu-toggle").GetAttribute("aria-expanded"));
    }
}
