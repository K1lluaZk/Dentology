using Bunit;
using Dentology.Client.Pages;

namespace Dentology.Client.Tests.Pages;

public class HomeTests : SpanishTestContext
{
    [Fact]
    public void Home_RendersSpanishHeadingFromResources()
    {
        var cut = Render<Home>();

        Assert.Equal("Bienvenido a Dentology", cut.Find("h1").TextContent);
    }
}
