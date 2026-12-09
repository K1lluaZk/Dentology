using Bunit;
using Dentology.Client.Layout;

namespace Dentology.Client.Tests.Layout;

public class NavMenuTests : SpanishTestContext
{
    [Fact]
    public void NavMenu_StartsCollapsed_AndTogglesOnClick()
    {
        var cut = Render<NavMenu>();

        Assert.Contains("collapse", cut.Find(".nav-scrollable").ClassList);

        cut.Find("button.navbar-toggler").Click();

        Assert.DoesNotContain("collapse", cut.Find(".nav-scrollable").ClassList);
    }

    [Fact]
    public void NavMenu_ShowsSpanishLabels()
    {
        var cut = Render<NavMenu>();

        Assert.Contains("Inicio", cut.Find("nav").TextContent);
    }
}
