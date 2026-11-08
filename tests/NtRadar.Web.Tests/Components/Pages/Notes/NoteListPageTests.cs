using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Common;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Enums;
using NtRadar.Web.Components.Pages.Notes;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Pages.Notes;

// Lista de Notas Técnicas (/notas): busca, filtros pela URL, chips, linhas/cards, paginação e estados
public class NoteListPageTests : BunitContext
{
    private IRenderedComponent<NoteList> RenderPage(FakeTechnicalNoteQueryService service, string query = "", bool signed = false)
    {
        Services.AddSingleton<ITechnicalNoteQueryService>(service);
        Services.AddSingleton<ICurrentUser>(signed ? FakeCurrentUser.Signed() : FakeCurrentUser.Anonymous());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/notas{query}");
        return Render<NoteList>();
    }

    private static PagedResult<TechnicalNoteListItemDto> Page(
        IReadOnlyList<TechnicalNoteListItemDto> items, int page = 1, int pageSize = 20, int? total = null) =>
        new(items, page, pageSize, total ?? items.Count);

    private static FakeTechnicalNoteQueryService Service(IReadOnlyList<TechnicalNoteListItemDto> items, int page = 1, int pageSize = 20, int? total = null) =>
        FakeTechnicalNoteQueryService.ForSearch(Page(items, page, pageSize, total));

    private static IReadOnlyList<TechnicalNoteListItemDto> TwoNotes() =>
    [
        RadarTestData.Note("2026.004", next: new NextMilestoneDto(new DateOnly(2026, 10, 20), MilestoneType.Production, "Produção", 12)),
        RadarTestData.Note("2026.003", version: null, status: AnalysisStatus.Pending, impact: null, requiresReview: true)
    ];

    [Fact]
    public void Header_HasEyebrowTitleAndSubtitle()
    {
        IRenderedComponent<NoteList> cut = RenderPage(Service(TwoNotes()));

        Assert.Equal("NOTAS TÉCNICAS", cut.Find(".page-header__eyebrow").TextContent.Trim(), ignoreCase: true);
        Assert.Equal("Notas Técnicas", cut.Find("h1").TextContent.Trim());
        Assert.False(string.IsNullOrWhiteSpace(cut.Find(".page-header__subtitle").TextContent));
    }

    [Fact]
    public void SearchBox_IsGetFormWithHelperThatPromisesOnlyNumberAndTitle()
    {
        IRenderedComponent<NoteList> cut = RenderPage(Service(TwoNotes()), "?q=ficha");

        IElement form = cut.Find("form.note-list__form");
        Assert.Equal("get", form.GetAttribute("method"));
        Assert.Equal("/notas", form.GetAttribute("action"));
        IElement input = cut.Find("input[name='q']");
        Assert.Equal("ficha", input.GetAttribute("value"));
        string helper = cut.Find("#note-search-help").TextContent;
        Assert.Contains("número", helper);
        Assert.Contains("título", helper);
        Assert.DoesNotContain("resumo", helper);
        Assert.Equal("note-search-help", input.GetAttribute("aria-describedby"));
    }

    [Fact]
    public void Query_IsBuiltFromTheUrl()
    {
        var service = Service(TwoNotes());

        RenderPage(service, "?q=ficha&categoria=cte&impacto=alto&analise=concluida&ordem=numero&pagina=2", signed: true);

        TechnicalNoteSearchQuery query = service.LastSearch!;
        Assert.Equal("ficha", query.Text);
        Assert.Equal(["CTE"], query.CategoryCodes);
        Assert.Equal(ImpactLevel.High, query.Impact);
        Assert.Equal(AnalysisStatus.Completed, query.AnalysisStatus);
        Assert.Equal(TechnicalNoteOrder.Number, query.Order);
        Assert.Equal(2, query.Page);
        Assert.Equal(FakeCurrentUser.Signed().UserId, query.UserId);
    }

    [Fact]
    public void Filters_SelectsReflectTheUrl()
    {
        IRenderedComponent<NoteList> cut = RenderPage(
            Service(TwoNotes()), "?categoria=mdfe&impacto=medio&analise=falhou&acompanhamento=implementada&ordem=numero", signed: true);

        Assert.Equal("MDFE", cut.Find("select[name='categoria'] option[selected]").GetAttribute("value"));
        Assert.Equal("medio", cut.Find("select[name='impacto'] option[selected]").GetAttribute("value"));
        Assert.Equal("falhou", cut.Find("select[name='analise'] option[selected]").GetAttribute("value"));
        Assert.Equal("implementada", cut.Find("select[name='acompanhamento'] option[selected]").GetAttribute("value"));
        Assert.Equal("numero", cut.Find("select[name='ordem'] option[selected]").GetAttribute("value"));
        Assert.Equal(["recentes", "numero"], cut.FindAll("select[name='ordem'] option").Select(o => o.GetAttribute("value")));
    }

    [Fact]
    public void TrackingFilter_IsHiddenAndIgnoredForAnonymous()
    {
        var service = Service(TwoNotes());

        IRenderedComponent<NoteList> cut = RenderPage(service, "?acompanhamento=implementada");

        Assert.Empty(cut.FindAll("select[name='acompanhamento']"));
        Assert.Null(service.LastSearch!.TrackingStatus);
        Assert.Null(service.LastSearch.UserId);
        Assert.Empty(cut.FindAll(".note-list__chips .chip"));
        Assert.Empty(cut.FindAll(".note-row__tracking"));
    }

    [Fact]
    public void TrackingFilter_IsAvailableAndSentWhenSignedIn()
    {
        var service = Service(TwoNotes());

        IRenderedComponent<NoteList> cut = RenderPage(service, "?acompanhamento=em-andamento", signed: true);

        Assert.NotEmpty(cut.FindAll("select[name='acompanhamento']"));
        Assert.Equal(TrackingStatus.InProgress, service.LastSearch!.TrackingStatus);
    }

    [Fact]
    public void FilterPanel_IsDetailsWithActiveCountInSummary()
    {
        IRenderedComponent<NoteList> cut = RenderPage(Service(TwoNotes()), "?categoria=cte&impacto=alto");

        IElement details = cut.Find("details.note-list__panel");
        Assert.Contains("Filtros (2)", details.QuerySelector("summary")!.TextContent);
        Assert.NotNull(details.QuerySelector("select[name='categoria']"));
        Assert.NotNull(details.QuerySelector("button[type='submit']"));
    }

    [Fact]
    public void Chips_EachActiveFilterIsALinkThatRemovesOnlyThatFilter()
    {
        IRenderedComponent<NoteList> cut = RenderPage(Service(TwoNotes()), "?q=ficha&categoria=cte&impacto=alto&pagina=2");

        IReadOnlyList<IElement> chips = cut.FindAll(".note-list__chips a.chip");
        Assert.Equal(3, chips.Count);
        Assert.Contains("ficha", chips[0].TextContent);
        Assert.Equal("/notas?categoria=CTE&impacto=alto", chips[0].GetAttribute("href"));
        Assert.Contains("CT-e", chips[1].TextContent);
        Assert.Equal("/notas?q=ficha&impacto=alto", chips[1].GetAttribute("href"));
        Assert.Equal("/notas?q=ficha&categoria=CTE", chips[2].GetAttribute("href"));
        Assert.StartsWith("Remover filtro", chips[1].GetAttribute("aria-label"));
        Assert.Equal("/notas", cut.Find(".note-list__chips a.note-list__clear").GetAttribute("href"));
    }

    [Fact]
    public void Chips_AreAbsentWithoutFilters()
    {
        IRenderedComponent<NoteList> cut = RenderPage(Service(TwoNotes()));

        Assert.Empty(cut.FindAll(".note-list__chips"));
    }

    [Fact]
    public void Results_ShowCountAndRowsWithAllColumns()
    {
        IRenderedComponent<NoteList> cut = RenderPage(Service(TwoNotes(), total: 462), signed: true);

        Assert.Contains("Mostrando 1–2 de 462", cut.Find(".note-list__count").TextContent);
        IReadOnlyList<IElement> rows = cut.FindAll(".note-row");
        Assert.Equal(2, rows.Count);

        IElement first = rows[0];
        Assert.Contains("2026.004", first.QuerySelector(".note-row__number")!.TextContent);
        Assert.Contains("v1.00", first.QuerySelector(".note-row__number")!.TextContent);
        Assert.Contains("Título da NT 2026.004", first.QuerySelector(".note-row__title")!.TextContent);
        Assert.Contains("CT-e", first.QuerySelector(".note-row__category")!.TextContent);
        Assert.Contains("Impacto alto", first.QuerySelector(".note-row__impact")!.TextContent);
        Assert.Contains("Analisada", first.QuerySelector(".note-row__analysis")!.TextContent);
        Assert.Contains("em 12 dias", first.QuerySelector(".note-row__deadline")!.TextContent);
        Assert.NotNull(first.QuerySelector(".note-row__tracking"));
        Assert.StartsWith("/notas/", first.QuerySelector("a.note-row__link")!.GetAttribute("href"));
    }

    [Fact]
    public void Rows_ShowReviewFlagAndPlaceholdersWhenMissingData()
    {
        IRenderedComponent<NoteList> cut = RenderPage(Service(TwoNotes()));

        IElement second = cut.FindAll(".note-row")[1];
        Assert.Contains("Datas em revisão", second.QuerySelector(".note-row__analysis")!.TextContent);
        Assert.Contains("Na fila", second.QuerySelector(".note-row__analysis")!.TextContent);
        Assert.DoesNotContain("v", second.QuerySelector(".note-row__number")!.TextContent.Replace("2026.003", ""));
        Assert.Contains("Sem prazos futuros", second.QuerySelector(".note-row__deadline")!.TextContent);
        Assert.Contains("—", second.QuerySelector(".note-row__impact")!.TextContent);
    }

    [Fact]
    public void Results_AlsoRenderTheSameNotesAsCardsForMobile()
    {
        IRenderedComponent<NoteList> cut = RenderPage(Service(TwoNotes()));

        Assert.Equal(2, cut.FindAll(".note-list__cards .note-card").Count);
        Assert.Contains("2026.004", cut.FindAll(".note-list__cards .note-card")[0].TextContent);
    }

    [Fact]
    public void Tracking_ShownOnRowsAndCardsWhenSignedIn()
    {
        TechnicalNoteListItemDto tracked = RadarTestData.Note("2026.007") with { TrackingStatus = TrackingStatus.Implemented };

        IRenderedComponent<NoteList> cut = RenderPage(Service([tracked]), signed: true);

        Assert.Contains("Implementada", cut.Find(".note-row__tracking").TextContent);
        Assert.Contains("Implementada", cut.Find(".note-list__cards .note-card").TextContent);
    }

    [Fact]
    public void Pagination_HasPreviousNextAndNumbersPreservingFilters()
    {
        IRenderedComponent<NoteList> cut = RenderPage(
            Service(TwoNotes(), page: 3, pageSize: 2, total: 10), "?categoria=cte&pagina=3");

        IElement nav = cut.Find("nav.pagination");
        Assert.Equal("Paginação", nav.GetAttribute("aria-label"));
        Assert.Equal("/notas?categoria=CTE&pagina=2", nav.QuerySelector("a[rel='prev']")!.GetAttribute("href"));
        Assert.Equal("/notas?categoria=CTE&pagina=4", nav.QuerySelector("a[rel='next']")!.GetAttribute("href"));
        Assert.Equal("/notas?categoria=CTE", nav.QuerySelector("a.pagination__page[href='/notas?categoria=CTE']")!.GetAttribute("href"));
        IElement current = nav.QuerySelector("[aria-current='page']")!;
        Assert.Equal("3", current.TextContent.Trim());
        Assert.Contains("Mostrando 5–6 de 10", cut.Find(".note-list__count").TextContent);
    }

    [Fact]
    public void Pagination_OnFirstPageDisablesPrevious_AndIsAbsentWithSinglePage()
    {
        IRenderedComponent<NoteList> first = RenderPage(Service(TwoNotes(), page: 1, pageSize: 2, total: 6));
        Assert.Empty(first.FindAll("a[rel='prev']"));
        Assert.Equal("true", first.Find(".pagination__prev").GetAttribute("aria-disabled"));
        Assert.NotNull(first.Find("a[rel='next']"));
    }

    [Fact]
    public void Pagination_AbsentWhenEverythingFitsInOnePage()
    {
        IRenderedComponent<NoteList> cut = RenderPage(Service(TwoNotes()));

        Assert.Empty(cut.FindAll("nav.pagination"));
    }

    [Fact]
    public void EmptyWithFilters_SuggestsClearingThem()
    {
        IRenderedComponent<NoteList> cut = RenderPage(Service([]), "?q=nada&ordem=numero");

        Assert.Contains("Nenhuma Nota Técnica encontrada", cut.Find(".empty-state__title").TextContent);
        IElement action = cut.Find(".empty-state a");
        Assert.Contains("Limpar filtros", action.TextContent);
        Assert.Equal("/notas?ordem=numero", action.GetAttribute("href"));
        Assert.Empty(cut.FindAll(".note-row"));
        Assert.Empty(cut.FindAll("nav.pagination"));
    }

    [Fact]
    public void EmptyWithoutFilters_ExplainsThereIsNothingYet()
    {
        IRenderedComponent<NoteList> cut = RenderPage(Service([]));

        Assert.Contains("ainda", cut.Find(".empty-state__description").TextContent);
        Assert.Empty(cut.FindAll(".empty-state a"));
    }

    [Fact]
    public void Failure_ShowsFriendlyErrorWithoutLeakingTheReason()
    {
        IRenderedComponent<NoteList> cut = RenderPage(FakeTechnicalNoteQueryService.FailingSearch(), "?categoria=cte");

        IElement alert = cut.Find("[role='alert']");
        Assert.Contains("Não foi possível carregar", alert.TextContent);
        Assert.DoesNotContain("falha simulada", cut.Markup);
        Assert.Equal("/notas?categoria=CTE", alert.QuerySelector("a")!.GetAttribute("href"));
        Assert.NotNull(cut.Find("form.note-list__form"));
        Assert.Empty(cut.FindAll(".note-row"));
    }

    [Fact]
    public void Loading_ShowsSkeletonsUntilTheQueryCompletes()
    {
        // Continuações assíncronas: o SetResult não executa o render dentro da thread do teste.
        var gate = new TaskCompletionSource<PagedResult<TechnicalNoteListItemDto>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new FakeTechnicalNoteQueryService((TechnicalNoteDetailDto?)null) { SearchHandler = _ => gate.Task };

        IRenderedComponent<NoteList> cut = RenderPage(service);

        // Espera o estado de render específico em vez de depender de tempo.
        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll("[aria-busy='true'] .skeleton"));
            Assert.Empty(cut.FindAll(".note-row"));
        });

        gate.SetResult(Page(TwoNotes()));
        cut.WaitForAssertion(() =>
        {
            Assert.Equal(2, cut.FindAll(".note-row").Count);
            Assert.Empty(cut.FindAll("[aria-busy='true']"));
            Assert.Empty(cut.FindAll(".skeleton"));
        });
    }
}
