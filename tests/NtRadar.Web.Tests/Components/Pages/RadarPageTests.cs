using AngleSharp.Dom;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.Radar;
using NtRadar.Domain.Enums;
using NtRadar.Web.Components.Pages;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Pages;

// Radar (/): cabeçalho, KPIs, "Próximos marcos", "Publicações recentes", estados de carregamento, vazio e erro
public class RadarPageTests : BunitContext
{
    private IRenderedComponent<Radar> RenderPage(FakeRadarQueryService service)
    {
        Services.AddSingleton<IRadarQueryService>(service);
        return Render<Radar>();
    }

    private static RadarSummaryDto FullSummary() => RadarTestData.Summary(
        recent:
        [
            RadarTestData.Note(number: "2026.004"),
            RadarTestData.Note(number: "2026.010", category: RadarTestData.NfeCategory, requiresReview: true),
            RadarTestData.Note(number: "2025.002", status: AnalysisStatus.InProgress, impact: null, summary: null),
        ],
        upcoming:
        [
            RadarTestData.Milestone(new DateOnly(2026, 10, 13), 5, number: "2026.004"),
            RadarTestData.Milestone(new DateOnly(2026, 11, 16), 39, MilestoneType.Production, number: "2026.010"),
        ]);

    [Fact]
    public void Header_HasEyebrowTitleSubtitleAndExploreAction()
    {
        IRenderedComponent<Radar> cut = RenderPage(new FakeRadarQueryService(FullSummary()));

        Assert.Equal("VISÃO GERAL", cut.Find(".page-header__eyebrow").TextContent.Trim(), ignoreCase: true);
        Assert.Equal("Radar de atualizações", cut.Find("h1").TextContent.Trim());
        Assert.False(string.IsNullOrWhiteSpace(cut.Find(".page-header__subtitle").TextContent));
        IElement action = cut.Find(".page-header__actions a");
        Assert.Equal("/notas", action.GetAttribute("href"));
        Assert.Contains("Explorar Notas Técnicas", action.TextContent);
    }

    [Fact]
    public void Kpis_ShowFourIndicatorsWithTabularNumbers()
    {
        var kpis = new RadarKpisDto(1462, 96, 9, 3, 4);
        IRenderedComponent<Radar> cut = RenderPage(new FakeRadarQueryService(RadarTestData.Summary(kpis: kpis)));

        IReadOnlyList<IElement> cards = cut.FindAll(".radar__kpis .kpi-card");
        Assert.Equal(4, cards.Count);
        Assert.All(cards, card => Assert.Contains("tabular-nums", card.QuerySelector(".kpi-card__value")!.ClassList));

        Assert.Contains("Monitoradas", cards[0].TextContent);
        Assert.Equal("1.462", cards[0].QuerySelector(".kpi-card__value")!.TextContent.Trim());
        Assert.Contains("Análises concluídas", cards[1].TextContent);
        Assert.Equal("96", cards[1].QuerySelector(".kpi-card__value")!.TextContent.Trim());
        Assert.Contains("Prazos em 30 dias", cards[2].TextContent);
        Assert.Equal("9", cards[2].QuerySelector(".kpi-card__value")!.TextContent.Trim());
        Assert.Contains("Categorias cobertas", cards[3].TextContent);
        Assert.Equal("3", cards[3].QuerySelector(".kpi-card__value")!.TextContent.Trim());
        Assert.Contains("de 4", cards[3].TextContent);
    }

    [Fact]
    public void DeadlinesKpi_IsHighlightedAndLinksToTimeline()
    {
        IRenderedComponent<Radar> cut = RenderPage(new FakeRadarQueryService(FullSummary()));

        IElement deadlines = cut.Find(".radar__kpis .radar__kpi--deadlines");
        Assert.Equal("a", deadlines.LocalName);
        Assert.StartsWith("/cronograma", deadlines.GetAttribute("href"));
        Assert.Equal("/notas", cut.FindAll(".radar__kpis .kpi-card")[0].GetAttribute("href"));
        Assert.Equal("/notas?analise=concluida", cut.FindAll(".radar__kpis .kpi-card")[1].GetAttribute("href"));
    }

    [Fact]
    public void UpcomingMilestones_ShowsStripWithLinkToTimeline()
    {
        IRenderedComponent<Radar> cut = RenderPage(new FakeRadarQueryService(FullSummary()));

        IElement section = cut.Find("section[aria-labelledby='radar-upcoming-title']");
        Assert.Equal("Próximos marcos", section.QuerySelector("h2")!.TextContent.Trim());
        Assert.Equal(2, section.QuerySelectorAll("li.upcoming__item").Length);
        Assert.Equal("/cronograma", section.QuerySelector(".radar__section-link")!.GetAttribute("href"));
    }

    [Fact]
    public void RecentPublications_ShowsOneNoteCardPerNoteInResponsiveGrid()
    {
        IRenderedComponent<Radar> cut = RenderPage(new FakeRadarQueryService(FullSummary()));

        IElement section = cut.Find("section[aria-labelledby='radar-recent-title']");
        Assert.Equal("Publicações recentes", section.QuerySelector("h2")!.TextContent.Trim());
        Assert.Equal("/notas", section.QuerySelector(".radar__section-link")!.GetAttribute("href"));
        Assert.Equal(3, section.QuerySelectorAll("ul.radar__grid > li > article.note-card").Length);
        Assert.Single(section.QuerySelectorAll(".note-card__review"));
    }

    [Fact]
    public void RequestsSixRecentAndFiveUpcoming()
    {
        var service = new FakeRadarQueryService(FullSummary());

        RenderPage(service);

        Assert.Equal(1, service.Calls);
        Assert.Equal(6, service.RecentCount);
        Assert.Equal(5, service.UpcomingCount);
    }

    [Fact]
    public void NoNotesYet_ShowsEmptyStateExplainingCollector()
    {
        var kpis = new RadarKpisDto(0, 0, 0, 0, 4);
        IRenderedComponent<Radar> cut = RenderPage(new FakeRadarQueryService(RadarTestData.Summary(kpis: kpis)));

        IElement empty = cut.Find("section[aria-labelledby='radar-recent-title'] .empty-state");
        Assert.Contains("Nenhuma Nota Técnica", empty.TextContent);
        Assert.Contains("a cada 6 horas", empty.TextContent);
        Assert.Empty(cut.FindAll("article.note-card"));
        Assert.Empty(cut.FindAll("section[aria-labelledby='radar-upcoming-title']"));
        Assert.Equal(4, cut.FindAll(".radar__kpis .kpi-card").Count);
    }

    [Fact]
    public void NotesButNoUpcomingMilestones_ShowsFriendlyMessageInStrip()
    {
        RadarSummaryDto summary = RadarTestData.Summary(recent: [RadarTestData.Note()]);
        IRenderedComponent<Radar> cut = RenderPage(new FakeRadarQueryService(summary));

        Assert.Contains("Nenhum marco vigente", cut.Find(".upcoming__empty").TextContent);
        Assert.Single(cut.FindAll("article.note-card"));
    }

    [Fact]
    public void WhileLoading_ShowsSkeletonsInBusyRegions_ThenContent()
    {
        var gate = new TaskCompletionSource<RadarSummaryDto>();
        IRenderedComponent<Radar> cut = RenderPage(new FakeRadarQueryService(() => gate.Task));

        Assert.Equal("Radar de atualizações", cut.Find("h1").TextContent.Trim());
        Assert.NotEmpty(cut.FindAll(".radar__kpis .skeleton"));
        Assert.NotEmpty(cut.FindAll("[aria-busy='true']"));
        Assert.Empty(cut.FindAll("article.note-card"));

        gate.SetResult(FullSummary());
        cut.WaitForState(() => cut.FindAll("article.note-card").Count == 3);

        Assert.Empty(cut.FindAll(".skeleton"));
        Assert.Empty(cut.FindAll("[aria-busy='true']"));
    }

    [Fact]
    public void ServiceFailure_ShowsFriendlyErrorAndKeepsHeader()
    {
        IRenderedComponent<Radar> cut = RenderPage(FakeRadarQueryService.Failing());

        Assert.Equal("Radar de atualizações", cut.Find("h1").TextContent.Trim());
        IElement error = cut.Find("[role='alert']");
        Assert.Contains("Não foi possível carregar", error.TextContent);
        Assert.DoesNotContain("falha simulada", cut.Markup);
        Assert.DoesNotContain("InvalidOperationException", cut.Markup);
        Assert.Empty(cut.FindAll(".skeleton"));
        Assert.Empty(cut.FindAll("article.note-card"));
    }
}
