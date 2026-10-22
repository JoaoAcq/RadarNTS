using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using NtRadar.Web.Components.Ui;

namespace NtRadar.Web.Tests.Components.Ui;

// Card, KpiCard, PageHeader, Skeleton e EmptyState
public class LayoutBlocksTests : BunitContext
{
    [Fact]
    public void Card_RendersTitleBodyAndActions()
    {
        IRenderedComponent<Card> cut = Render<Card>(parameters => parameters
            .Add(p => p.Title, "Publicações recentes")
            .Add(p => p.Actions, (RenderFragment)(builder => builder.AddMarkupContent(0, "<a href=\"notas\">Ver todas</a>")))
            .AddChildContent("<p>Conteúdo</p>"));

        IElement card = cut.Find(".card");
        Assert.Equal("Publicações recentes", cut.Find(".card__title").TextContent);
        Assert.Equal("Conteúdo", cut.Find(".card__body p").TextContent);
        Assert.Equal("Ver todas", cut.Find(".card__actions a").TextContent);
        Assert.False(card.ClassList.Contains("card--interactive"));
    }

    [Fact]
    public void Card_TitleIsH3ByDefault() =>
        Assert.Single(Render<Card>(parameters => parameters.Add(p => p.Title, "T")).FindAll("h3.card__title"));

    [Theory]
    [InlineData(2, "h2")]
    [InlineData(3, "h3")]
    [InlineData(4, "h4")]
    [InlineData(5, "h5")]
    [InlineData(6, "h6")]
    public void Card_HeadingLevelSetsTitleElement(int level, string tag)
    {
        IRenderedComponent<Card> cut = Render<Card>(parameters => parameters
            .Add(p => p.Title, "Seção")
            .Add(p => p.HeadingLevel, level));

        Assert.Equal("Seção", cut.Find($"{tag}.card__title").TextContent);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    public void Card_InvalidHeadingLevel_Throws(int level) =>
        Assert.ThrowsAny<ArgumentOutOfRangeException>(() => Render<Card>(parameters => parameters
            .Add(p => p.Title, "Seção")
            .Add(p => p.HeadingLevel, level)));

    [Fact]
    public void Card_WithoutTitle_HasNoHeader()
    {
        IRenderedComponent<Card> cut = Render<Card>(parameters => parameters
            .Add(p => p.Interactive, true)
            .AddChildContent("x"));

        Assert.Empty(cut.FindAll(".card__header"));
        Assert.True(cut.Find(".card").ClassList.Contains("card--interactive"));
    }

    [Fact]
    public void KpiCard_RendersLabelValueAndHintWithTabularNumbers()
    {
        IRenderedComponent<KpiCard> cut = Render<KpiCard>(parameters => parameters
            .Add(p => p.Label, "Prazos em 30 dias")
            .Add(p => p.Value, "12")
            .Add(p => p.Hint, "3 obrigatoriedades")
            .Add(p => p.Icon, "calendar"));

        Assert.Equal("Prazos em 30 dias", cut.Find(".kpi-card__label").TextContent);
        IElement value = cut.Find(".kpi-card__value");
        Assert.Equal("12", value.TextContent);
        Assert.True(value.ClassList.Contains("tabular-nums"));
        Assert.Equal("3 obrigatoriedades", cut.Find(".kpi-card__hint").TextContent);
        Assert.Single(cut.FindAll("svg.icon"));
        Assert.True(cut.Find(".kpi-card").ClassList.Contains("kpi-card--default"));
    }

    [Theory]
    [InlineData(KpiVariant.Highlight, "kpi-card--highlight")]
    [InlineData(KpiVariant.Dark, "kpi-card--dark")]
    public void KpiCard_VariantSetsClass(KpiVariant variant, string expectedClass)
    {
        IRenderedComponent<KpiCard> cut = Render<KpiCard>(parameters => parameters
            .Add(p => p.Label, "NTs")
            .Add(p => p.Value, "48")
            .Add(p => p.Variant, variant));

        Assert.True(cut.Find(".kpi-card").ClassList.Contains(expectedClass));
        Assert.Empty(cut.FindAll(".kpi-card__hint"));
    }

    [Fact]
    public void KpiCard_WithHref_IsLink()
    {
        IRenderedComponent<KpiCard> cut = Render<KpiCard>(parameters => parameters
            .Add(p => p.Label, "Obrigatoriedades")
            .Add(p => p.Value, "4")
            .Add(p => p.Href, "cronograma?tipo=obrigatoriedade"));

        Assert.Equal("cronograma?tipo=obrigatoriedade", cut.Find("a.kpi-card").GetAttribute("href"));
    }

    [Fact]
    public void PageHeader_RendersEyebrowTitleSubtitleAndActions()
    {
        IRenderedComponent<PageHeader> cut = Render<PageHeader>(parameters => parameters
            .Add(p => p.Eyebrow, "Visão geral")
            .Add(p => p.Title, "Radar de atualizações")
            .Add(p => p.Subtitle, "O que saiu nos portais fiscais.")
            .Add(p => p.Actions, (RenderFragment)(builder => builder.AddMarkupContent(0, "<button>Atualizar</button>"))));

        Assert.Equal("Visão geral", cut.Find(".page-header__eyebrow").TextContent);
        Assert.Equal("Radar de atualizações", cut.Find("h1.page-header__title").TextContent);
        Assert.Equal("O que saiu nos portais fiscais.", cut.Find(".page-header__subtitle").TextContent);
        Assert.Equal("Atualizar", cut.Find(".page-header__actions button").TextContent);
    }

    [Fact]
    public void PageHeader_OptionalSlotsAreOmitted()
    {
        IRenderedComponent<PageHeader> cut = Render<PageHeader>(parameters => parameters.Add(p => p.Title, "Cronograma"));

        Assert.Single(cut.FindAll("h1"));
        Assert.Empty(cut.FindAll(".page-header__eyebrow"));
        Assert.Empty(cut.FindAll(".page-header__subtitle"));
        Assert.Empty(cut.FindAll(".page-header__actions"));
    }

    [Fact]
    public void Skeleton_IsDecorativeAndRendersLines()
    {
        IRenderedComponent<Skeleton> cut = Render<Skeleton>(parameters => parameters
            .Add(p => p.Variant, SkeletonVariant.Text)
            .Add(p => p.Lines, 3));

        IElement root = cut.Find(".skeleton-group");
        Assert.Equal("true", root.GetAttribute("aria-hidden"));
        Assert.Equal(3, cut.FindAll(".skeleton.skeleton--text").Count);
    }

    [Fact]
    public void Skeleton_BlockUsesGivenSize()
    {
        IRenderedComponent<Skeleton> cut = Render<Skeleton>(parameters => parameters
            .Add(p => p.Variant, SkeletonVariant.Block)
            .Add(p => p.Width, "100%")
            .Add(p => p.Height, "120px"));

        IElement block = cut.Find(".skeleton--block");
        Assert.Contains("width: 100%", block.GetAttribute("style"));
        Assert.Contains("height: 120px", block.GetAttribute("style"));
    }

    [Fact]
    public void EmptyState_RendersIconTitleDescriptionAndAction()
    {
        IRenderedComponent<EmptyState> cut = Render<EmptyState>(parameters => parameters
            .Add(p => p.Title, "Nenhuma NT encontrada")
            .Add(p => p.Description, "Ajuste os filtros para ver mais resultados.")
            .Add(p => p.Action, (RenderFragment)(builder => builder.AddMarkupContent(0, "<a href=\"notas\">Limpar filtros</a>"))));

        Assert.Single(cut.FindAll(".empty-state svg.icon"));
        Assert.Equal("Nenhuma NT encontrada", cut.Find(".empty-state__title").TextContent);
        Assert.Equal("Ajuste os filtros para ver mais resultados.", cut.Find(".empty-state__description").TextContent);
        Assert.Equal("Limpar filtros", cut.Find(".empty-state__action a").TextContent);
    }

    [Fact]
    public void EmptyState_WithoutOptionalParts()
    {
        IRenderedComponent<EmptyState> cut = Render<EmptyState>(parameters => parameters.Add(p => p.Title, "Nada por aqui"));

        Assert.Empty(cut.FindAll(".empty-state__description"));
        Assert.Empty(cut.FindAll(".empty-state__action"));
    }
}
