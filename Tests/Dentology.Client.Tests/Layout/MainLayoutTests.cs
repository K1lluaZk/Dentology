using Bunit;
using Dentology.Client.Layout;
using Dentology.Client.Shared.Auth;
using Dentology.Client.Tests.Auth;
using Dentology.Contracts.Auth;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Client.Tests.Layout;

public class MainLayoutTests : SpanishTestContext
{
    private readonly FakeSessionService _session = new();

    public MainLayoutTests() => Services.AddSingleton<ISessionService>(_session);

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

    [Fact]
    public void SignOut_EndsTheSession_AndGoesToLogin()
    {
        AddAuthorization().SetAuthorized("Laura Peña");
        var cut = Render<MainLayout>(p => p.Add(x => x.Body, "<p>contenido</p>"));

        cut.Find(".sign-out").Click();

        Assert.Equal(1, _session.SignOutCalls);
        Assert.EndsWith("/login", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void Anonymous_HasNoSignOutButton()
    {
        AddAuthorization();

        var cut = Render<MainLayout>(p => p.Add(x => x.Body, "<p>contenido</p>"));

        Assert.Empty(cut.FindAll(".sign-out"));
    }
}
