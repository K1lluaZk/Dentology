using Bunit;
using Dentology.Client.Shared.Components;

namespace Dentology.Client.Tests.Shared;

public class PageHeaderTests : SpanishTestContext
{
    [Fact]
    public void RendersTitleEyebrowSubtitleAndActions()
    {
        var cut = Render<PageHeader>(p => p
            .Add(x => x.Title, "Agenda")
            .Add(x => x.Eyebrow, "Operación")
            .Add(x => x.Subtitle, "Organiza las citas.")
            .Add(x => x.Actions, "<button>Nueva cita</button>"));

        Assert.Equal("Agenda", cut.Find("h1").TextContent);
        Assert.Equal("Operación", cut.Find(".eyebrow").TextContent);
        Assert.Equal("Organiza las citas.", cut.Find(".subtitle").TextContent);
        Assert.Equal("Nueva cita", cut.Find(".actions button").TextContent);
    }

    [Fact]
    public void OmitsOptionalParts_WhenNotGiven()
    {
        var cut = Render<PageHeader>(p => p.Add(x => x.Title, "Agenda"));

        Assert.Empty(cut.FindAll(".eyebrow"));
        Assert.Empty(cut.FindAll(".subtitle"));
        Assert.Empty(cut.FindAll(".actions"));
    }
}
