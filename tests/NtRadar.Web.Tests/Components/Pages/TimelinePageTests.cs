using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.Timeline;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Enums;
using NtRadar.Web.Components.Pages;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Pages;

// Cronograma (/cronograma): cabeçalho, pipeline, KPIs clicáveis, filtros pela URL, linha do tempo por mês e estados
public class TimelinePageTests : BunitContext
{
    private IRenderedComponent<Timeline> RenderPage(FakeTimelineQueryService service, string query = "", bool signed = false)
    {
        Services.AddSingleton<ITimelineQueryService>(service);
        Services.AddSingleton<ICurrentUser>(signed ? FakeCurrentUser.Signed() : FakeCurrentUser.Anonymous());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/cronograma{query}");
        return Render<Timeline>();
    }

    private static TimelineDto Dto(
        IReadOnlyList<TimelineItemDto>? items = null,
        TimelineKpisDto? kpis = null,
        IReadOnlyList<string>? categories = null,
        bool preferred = false) =>
        new(kpis ?? new TimelineKpisDto(541, 9, 24, 508), items ?? [], categories ?? [], preferred, new DateOnly(2026, 10, 8));

    private static TimelineDto FullDto() => Dto(
    [
        RadarTestData.Milestone(new DateOnly(2026, 10, 8), 0, MilestoneType.Homologation, "2026.001"),
        RadarTestData.Milestone(new DateOnly(2026, 10, 20), 12, MilestoneType.Production, "2026.004"),
        RadarTestData.Milestone(new DateOnly(2026, 11, 3), 26, MilestoneType.Mandatory, "2026.010"),
        RadarTestData.Milestone(new DateOnly(2026, 11, 30), 53, MilestoneType.Production, "2025.002"),
    ]);

    [Fact]
    public void Header_HasEyebrowTitleSubtitleAndPersonalizeAction()
    {
        IRenderedComponent<Timeline> cut = RenderPage(new FakeTimelineQueryService(FullDto()));

        Assert.Equal("CENTRAL DE IMPLEMENTAÇÃO", cut.Find(".page-header__eyebrow").TextContent.Trim(), ignoreCase: true);
        Assert.Equal("Cronograma fiscal", cut.Find("h1").TextContent.Trim());
        Assert.False(string.IsNullOrWhiteSpace(cut.Find(".page-header__subtitle").TextContent));
        IElement action = cut.Find(".page-header__actions a");
        Assert.Equal("/perfil", action.GetAttribute("href"));
        Assert.Contains("Personalizar categorias", action.TextContent);
    }

    [Fact]
    public void Pipeline_ShowsFourStagesInOrderWithTypeLinks()
    {
        IRenderedComponent<Timeline> cut = RenderPage(new FakeTimelineQueryService(FullDto()), "?categoria=cte");

        IReadOnlyList<IElement> labels = cut.FindAll(".pipeline__label");
        Assert.Equal(["Desenvolvimento", "Homologação", "Produção", "Obrigatoriedade"], labels.Select(l => l.TextContent.Trim()));
        IReadOnlyList<IElement> links = cut.FindAll("a.pipeline__chip");
        Assert.Equal(3, links.Count);
        Assert.Equal("/cronograma?categoria=CTE&tipo=homologacao", links[0].GetAttribute("href"));
        Assert.Equal("/cronograma?categoria=CTE&tipo=obrigatoriedade", links[2].GetAttribute("href"));
    }

    [Fact]
    public void Pipeline_SelectedTypeIsCurrentAndLinkClearsIt()
    {
        IRenderedComponent<Timeline> cut = RenderPage(new FakeTimelineQueryService(FullDto()), "?tipo=producao");

        IElement selected = cut.Find("a.pipeline__chip[aria-current='true']");
        Assert.Contains("Produção", selected.TextContent);
        Assert.Equal("/cronograma", selected.GetAttribute("href"));
    }

    [Fact]
    public void Kpis_ShowFourClickableIndicatorsThatSetThePeriod()
    {
        IRenderedComponent<Timeline> cut = RenderPage(new FakeTimelineQueryService(FullDto()), "?tipo=producao");

        IReadOnlyList<IElement> cards = cut.FindAll(".timeline-page__kpis a.kpi-card");
        Assert.Equal(4, cards.Count);
        Assert.Equal(["541", "9", "24", "508"], cards.Select(c => c.QuerySelector(".kpi-card__value")!.TextContent.Trim()));
        Assert.Equal("/cronograma?tipo=producao&periodo=todos", cards[0].GetAttribute("href"));
        Assert.Equal("/cronograma?tipo=producao&periodo=30dias", cards[1].GetAttribute("href"));
        Assert.Equal("/cronograma?tipo=producao", cards[2].GetAttribute("href"));
        Assert.Equal("/cronograma?tipo=producao&periodo=ocorridos", cards[3].GetAttribute("href"));
        Assert.Contains("timeline-page__kpi--soon", cards[1].ClassList);
        Assert.Contains("timeline-page__kpi--past", cards[3].ClassList);
    }

    [Fact]
    public void Kpis_MarkTheCurrentPeriod()
    {
        IRenderedComponent<Timeline> cut = RenderPage(new FakeTimelineQueryService(FullDto()), "?periodo=ocorridos");

        IElement current = cut.Find(".timeline-page__kpis a.kpi-card[aria-current='true']");
        Assert.Contains("Já ocorridos", current.TextContent);
    }

    [Fact]
    public void Timeline_GroupsItemsByMonthInOrder()
    {
        IRenderedComponent<Timeline> cut = RenderPage(new FakeTimelineQueryService(FullDto()));

        IReadOnlyList<IElement> groups = cut.FindAll("section.timeline__group");
        Assert.Equal(2, groups.Count);
        Assert.Equal("Outubro 2026", groups[0].QuerySelector("h2")!.TextContent.Trim());
        Assert.Equal(2, groups[0].QuerySelectorAll("li.timeline__item").Length);
        Assert.Equal("Novembro 2026", groups[1].QuerySelector("h2")!.TextContent.Trim());
        Assert.Equal(2, groups[1].QuerySelectorAll("li.timeline__item").Length);
    }

    [Fact]
    public void Item_ShowsDateTypeCountdownAndNoteLink()
    {
        Guid noteId = Guid.NewGuid();
        TimelineDto dto = Dto([RadarTestData.Milestone(new DateOnly(2026, 11, 3), 26, MilestoneType.Production, "2025.002", noteId)]);
        IRenderedComponent<Timeline> cut = RenderPage(new FakeTimelineQueryService(dto));

        IElement item = cut.Find("li.timeline__item");
        Assert.Equal("2026-11-03", item.QuerySelector("time")!.GetAttribute("datetime"));
        Assert.Equal("03", item.QuerySelector(".timeline__day")!.TextContent.Trim());
        Assert.Contains("Produção", item.QuerySelector(".timeline__type")!.TextContent);
        Assert.Contains("em 26 dias", item.QuerySelector(".timeline__countdown")!.TextContent);
        Assert.Contains("badge--warning", item.QuerySelector(".timeline__countdown")!.ClassName);
        IElement link = item.QuerySelector("a.timeline__link")!;
        Assert.Equal($"/notas/{noteId}", link.GetAttribute("href"));
        Assert.Contains("CT-e · Nota Técnica 2025.002 v1.00", link.TextContent.Trim());
        Assert.Contains("Descrição do marco", item.QuerySelector(".timeline__description")!.TextContent);
    }

    [Fact]
    public void Item_TodayHasSpecialStateAndNearDeadlineIsDanger()
    {
        IRenderedComponent<Timeline> cut = RenderPage(new FakeTimelineQueryService(FullDto()));

        IElement today = cut.FindAll("li.timeline__item")[0];
        Assert.Contains("timeline__item--today", today.ClassList);
        Assert.Contains("hoje", today.QuerySelector(".timeline__countdown")!.TextContent);
        Assert.Contains("badge--danger", today.QuerySelector(".timeline__countdown")!.ClassName);
    }

    [Fact]
    public void Item_PastIsMuted()
    {
        TimelineDto dto = Dto([RadarTestData.Milestone(new DateOnly(2026, 9, 1), -37)]);
        IRenderedComponent<Timeline> cut = RenderPage(new FakeTimelineQueryService(dto), "?periodo=ocorridos");

        IElement item = cut.Find("li.timeline__item");
        Assert.Contains("timeline__item--past", item.ClassList);
        Assert.Contains("há 37 dias", item.QuerySelector(".timeline__countdown")!.TextContent);
    }

    [Fact]
    public void Filters_ReflectTheUrl()
    {
        IRenderedComponent<Timeline> cut = RenderPage(
            new FakeTimelineQueryService(FullDto()), "?categoria=mdfe&tipo=homologacao&periodo=todos", signed: true);

        Assert.Equal("MDFE", cut.Find("select[name='categoria'] option[selected]").GetAttribute("value"));
        Assert.Equal("homologacao", cut.Find("select[name='tipo'] option[selected]").GetAttribute("value"));
        Assert.Equal("todos", cut.Find("select[name='periodo'] option[selected]").GetAttribute("value"));
        IElement form = cut.Find("form.timeline-page__filters");
        Assert.Equal("get", form.GetAttribute("method"));
        Assert.Equal("/cronograma", form.GetAttribute("action"));
    }

    [Fact]
    public void Filters_BuildTheQueryFromTheUrl()
    {
        var service = new FakeTimelineQueryService(FullDto());

        RenderPage(service, "?categoria=cte&tipo=producao&periodo=ocorridos", signed: true);

        TimelineQuery query = service.LastQuery!;
        Assert.Equal(["CTE"], query.CategoryCodes);
        Assert.False(query.IncludeAllCategories);
        Assert.Equal(MilestoneType.Production, query.Type);
        Assert.Equal(TimelinePeriod.Past, query.Period);
        Assert.Equal(FakeCurrentUser.Signed().UserId, query.UserId);
    }

    [Fact]
    public void Defaults_SignedInUsesProfileCategoriesAndUpcoming()
    {
        var service = new FakeTimelineQueryService(FullDto());

        RenderPage(service, signed: true);

        TimelineQuery query = service.LastQuery!;
        Assert.Null(query.CategoryCodes);
        Assert.False(query.IncludeAllCategories);
        Assert.Null(query.Type);
        Assert.Equal(TimelinePeriod.Upcoming, query.Period);
        Assert.NotNull(query.UserId);
    }

    [Fact]
    public void TodasCategory_RequestsAllCategories()
    {
        var service = new FakeTimelineQueryService(FullDto());

        IRenderedComponent<Timeline> cut = RenderPage(service, "?categoria=todas", signed: true);

        Assert.True(service.LastQuery!.IncludeAllCategories);
        Assert.Equal("todas", cut.Find("select[name='categoria'] option[selected]").GetAttribute("value"));
        Assert.Empty(cut.FindAll(".timeline-page__profile-note"));
    }

    [Fact]
    public void Anonymous_HasNoUserIdAndNoProfileOption()
    {
        var service = new FakeTimelineQueryService(FullDto());

        IRenderedComponent<Timeline> cut = RenderPage(service);

        Assert.Null(service.LastQuery!.UserId);
        Assert.DoesNotContain(cut.FindAll("select[name='categoria'] option"), o => o.GetAttribute("value") == "todas");
    }

    [Fact]
    public void ProfileCategories_ShowNoteWithLinkToShowAll()
    {
        TimelineDto dto = Dto(FullDto().Items, categories: ["NFE", "CTE"], preferred: true);
        IRenderedComponent<Timeline> cut = RenderPage(new FakeTimelineQueryService(dto), "?tipo=producao", signed: true);

        IElement note = cut.Find(".timeline-page__profile-note");
        Assert.Contains("Mostrando suas categorias", note.TextContent);
        Assert.Contains("NF-e/NFC-e, CT-e", note.TextContent);
        Assert.Equal("/cronograma?categoria=todas&tipo=producao", note.QuerySelector("a")!.GetAttribute("href"));
        Assert.Equal("/perfil", note.QuerySelectorAll("a")[1].GetAttribute("href"));
    }

    [Fact]
    public void NotUsingProfile_HidesNote()
    {
        IRenderedComponent<Timeline> cut = RenderPage(new FakeTimelineQueryService(FullDto()), signed: true);

        Assert.Empty(cut.FindAll(".timeline-page__profile-note"));
    }

    [Fact]
    public void NoItems_ShowsEmptyStateWithLinkToAllPeriods()
    {
        IRenderedComponent<Timeline> cut = RenderPage(new FakeTimelineQueryService(Dto()));

        IElement empty = cut.Find(".empty-state");
        Assert.Contains("Nenhum marco encontrado", empty.TextContent);
        Assert.Equal("/cronograma?periodo=todos", empty.QuerySelector("a")!.GetAttribute("href"));
        Assert.Empty(cut.FindAll("li.timeline__item"));
        Assert.Equal(4, cut.FindAll(".timeline-page__kpis .kpi-card").Count);
    }

    [Fact]
    public void NoItemsInAllPeriods_OffersClearingFilters()
    {
        IRenderedComponent<Timeline> cut = RenderPage(new FakeTimelineQueryService(Dto()), "?periodo=todos&tipo=producao");

        Assert.Equal("/cronograma", cut.Find(".empty-state a").GetAttribute("href"));
    }

    [Fact]
    public void WhileLoading_ShowsSkeletonsThenContent()
    {
        var gate = new TaskCompletionSource<TimelineDto>();
        IRenderedComponent<Timeline> cut = RenderPage(new FakeTimelineQueryService(_ => gate.Task));

        Assert.Equal("Cronograma fiscal", cut.Find("h1").TextContent.Trim());
        Assert.NotEmpty(cut.FindAll(".skeleton"));
        Assert.NotEmpty(cut.FindAll("[aria-busy='true']"));
        Assert.Empty(cut.FindAll("li.timeline__item"));

        gate.SetResult(FullDto());
        cut.WaitForState(() => cut.FindAll("li.timeline__item").Count == 4);

        Assert.Empty(cut.FindAll(".skeleton"));
        Assert.Empty(cut.FindAll("[aria-busy='true']"));
    }

    [Fact]
    public void ServiceFailure_ShowsFriendlyErrorKeepingHeaderAndFilters()
    {
        IRenderedComponent<Timeline> cut = RenderPage(FakeTimelineQueryService.Failing(), "?tipo=producao");

        Assert.Equal("Cronograma fiscal", cut.Find("h1").TextContent.Trim());
        IElement error = cut.Find("[role='alert']");
        Assert.Contains("Não foi possível carregar", error.TextContent);
        Assert.Equal("/cronograma?tipo=producao", error.QuerySelector("a")!.GetAttribute("href"));
        Assert.DoesNotContain("falha simulada", cut.Markup);
        Assert.DoesNotContain("InvalidOperationException", cut.Markup);
        Assert.Empty(cut.FindAll(".skeleton"));
        Assert.Empty(cut.FindAll("li.timeline__item"));
        Assert.NotEmpty(cut.FindAll("form.timeline-page__filters"));
    }
}
