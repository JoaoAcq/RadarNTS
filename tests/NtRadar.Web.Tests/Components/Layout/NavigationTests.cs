using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Web.Components.Layout;

namespace NtRadar.Web.Tests.Components.Layout;

// Menu lateral (desktop/trilho) e barra inferior (celular): os mesmos 4 destinos, com aria-current no ativo
public class NavigationTests : BunitContext
{
    public static TheoryData<string, string> ActiveRoutes => new()
    {
        { "", "Visão geral" },
        { "notas", "Notas Técnicas" },
        { "notas/7a1d0c4e-0000-0000-0000-000000000001", "Notas Técnicas" },
        { "cronograma", "Cronograma" },
        { "perfil", "Meu perfil" },
    };

    [Fact]
    public void SideNav_HasTheFourDestinationsInOrder()
    {
        IRenderedComponent<SideNav> cut = Render<SideNav>();

        IElement nav = cut.Find("nav");
        Assert.Equal("Menu principal", nav.GetAttribute("aria-label"));

        IReadOnlyList<IElement> links = cut.FindAll(".side-nav__link");
        Assert.Equal(["", "notas", "cronograma", "perfil"], links.Select(link => link.GetAttribute("href")));
        Assert.Equal(
            ["Visão geral", "Notas Técnicas", "Cronograma", "Meu perfil"],
            links.Select(link => link.QuerySelector(".side-nav__label")!.TextContent.Trim()));
        Assert.All(links, link => Assert.NotNull(link.QuerySelector("svg")));
    }

    [Theory]
    [MemberData(nameof(ActiveRoutes))]
    public void SideNav_MarksOnlyTheCurrentRoute(string route, string expectedLabel)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(route);

        IRenderedComponent<SideNav> cut = Render<SideNav>();

        IElement current = Assert.Single(cut.FindAll(".side-nav__link[aria-current='page']"));
        Assert.Equal(expectedLabel, current.QuerySelector(".side-nav__label")!.TextContent.Trim());
        Assert.Contains("active", current.ClassList);
    }

    [Fact]
    public void SideNav_RailShowsLabelAsTooltip()
    {
        IRenderedComponent<SideNav> cut = Render<SideNav>();

        // No trilho (tablet) o rótulo vira dica; o title garante a dica nativa também
        Assert.All(cut.FindAll(".side-nav__link"), link =>
            Assert.Equal(link.QuerySelector(".side-nav__label")!.TextContent.Trim(), link.GetAttribute("title")));
    }

    [Fact]
    public void BottomNav_HasTheFourDestinationsWithShortLabels()
    {
        IRenderedComponent<BottomNav> cut = Render<BottomNav>();

        Assert.Equal("Navegação inferior", cut.Find("nav").GetAttribute("aria-label"));
        IReadOnlyList<IElement> links = cut.FindAll(".bottom-nav__link");
        Assert.Equal(["", "notas", "cronograma", "perfil"], links.Select(link => link.GetAttribute("href")));
        Assert.Equal(
            ["Visão geral", "Notas", "Cronograma", "Perfil"],
            links.Select(link => link.QuerySelector(".bottom-nav__label")!.TextContent.Trim()));
        Assert.All(links, link => Assert.NotNull(link.QuerySelector("svg")));
    }

    [Theory]
    [MemberData(nameof(ActiveRoutes))]
    public void BottomNav_MarksOnlyTheCurrentRoute(string route, string expectedLabel)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(route);

        IRenderedComponent<BottomNav> cut = Render<BottomNav>();

        IElement current = Assert.Single(cut.FindAll(".bottom-nav__link[aria-current='page']"));
        string expectedHref = NavigationItems.All.Single(item => item.Label == expectedLabel).Href;
        Assert.Equal(expectedHref, current.GetAttribute("href"));
    }
}
