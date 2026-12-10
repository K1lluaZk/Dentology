using Bunit;
using Dentology.Client.Layout;
using Dentology.Contracts.Auth;

namespace Dentology.Client.Tests.Layout;

public class MainLayoutTests : SpanishTestContext
{
    [Fact]
    public void SignedInUser_IsShownInTheTopBar()
    {
        AddAuthorization().SetAuthorized("Laura Peña").SetRoles(Roles.Receptionist);

        var cut = Render<MainLayout>(p => p.Add(x => x.Body, "<p>contenido</p>"));

        Assert.Equal("Laura Peña", cut.Find(".user-chip").TextContent);
        Assert.Equal("contenido", cut.Find("main p").TextContent);
    }

    [Fact]
    public void Anonymous_HasNoUserChip()
    {
        AddAuthorization();

        var cut = Render<MainLayout>(p => p.Add(x => x.Body, "<p>contenido</p>"));

        Assert.Empty(cut.FindAll(".user-chip"));
    }
}
