using AngleSharp.Dom;
using Bunit;
using NtRadar.Web.Components.Ui;

namespace NtRadar.Web.Tests.Components.Ui;

public class IconTests : BunitContext
{
    [Fact]
    public void KnownIcon_RendersDecorativeSvg()
    {
        IRenderedComponent<Icon> cut = Render<Icon>(parameters => parameters.Add(p => p.Name, "calendar"));

        IElement svg = cut.Find("svg");
        Assert.Equal("true", svg.GetAttribute("aria-hidden"));
        Assert.Equal("false", svg.GetAttribute("focusable"));
        Assert.Equal("0 0 24 24", svg.GetAttribute("viewBox"));
        Assert.Equal("20", svg.GetAttribute("width"));
        Assert.Equal("currentColor", svg.GetAttribute("stroke"));
        Assert.NotEmpty(svg.Children);
        Assert.Null(svg.GetAttribute("role"));
    }

    [Fact]
    public void WithTitle_IsExposedAsImage()
    {
        IRenderedComponent<Icon> cut = Render<Icon>(parameters => parameters
            .Add(p => p.Name, "radar")
            .Add(p => p.Title, "Coleta em andamento"));

        IElement svg = cut.Find("svg");
        Assert.Null(svg.GetAttribute("aria-hidden"));
        Assert.Equal("img", svg.GetAttribute("role"));
        Assert.Equal("Coleta em andamento", svg.GetAttribute("aria-label"));
        Assert.Equal("Coleta em andamento", cut.Find("svg > title").TextContent);
    }

    [Fact]
    public void Size_SetsWidthAndHeight()
    {
        IRenderedComponent<Icon> cut = Render<Icon>(parameters => parameters
            .Add(p => p.Name, "search")
            .Add(p => p.Size, 16));

        IElement svg = cut.Find("svg");
        Assert.Equal("16", svg.GetAttribute("width"));
        Assert.Equal("16", svg.GetAttribute("height"));
    }

    [Fact]
    public void ExtraClass_IsAppendedToBaseClass()
    {
        IRenderedComponent<Icon> cut = Render<Icon>(parameters => parameters
            .Add(p => p.Name, "search")
            .Add(p => p.Class, "spin"));

        IElement svg = cut.Find("svg");
        Assert.True(svg.ClassList.Contains("icon"));
        Assert.True(svg.ClassList.Contains("spin"));
    }

    [Fact]
    public void UnknownIcon_RendersNothing()
    {
        IRenderedComponent<Icon> cut = Render<Icon>(parameters => parameters.Add(p => p.Name, "nao-existe"));

        Assert.Empty(cut.FindAll("svg"));
        Assert.True(string.IsNullOrWhiteSpace(cut.Markup));
    }

    [Fact]
    public void Registry_IsSmallAndNamesAreKebabCase()
    {
        Assert.NotEmpty(Icons.Names);
        Assert.All(Icons.Names, name => Assert.Matches("^[a-z0-9]+(-[a-z0-9]+)*$", name));
        Assert.True(Icons.Exists("radar"));
        Assert.False(Icons.Exists("nao-existe"));
    }
}
