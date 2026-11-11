using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Common;
using NtRadar.Application.Features.Categories;
using NtRadar.Application.Features.Analysis;
using NtRadar.Application.Features.TechnicalNotes;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Common;
using NtRadar.Domain.Enums;
using NtRadar.Web.Components.Pages.Notes;
using NtRadar.Web.Presentation;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Pages.Notes;

// Detalhe da NT (/notas/{id}): cabeçalho, versões, cartões de data, abas por URL, marcos, estados da análise
// e as ações de revisão (T-304) só para usuário autenticado
public class NoteDetailPageTests : BunitContext
{
    private readonly FakeNoteReviewActions _actions = new();
    private readonly FakeTrackingActions _trackingActions = new();

    private IRenderedComponent<NoteDetail> RenderPage(
        TechnicalNoteDetailDto? detail,
        bool signed = false,
        string query = "",
        FakeTechnicalNoteQueryService? service = null)
    {
        Services.AddSingleton<ITechnicalNoteQueryService>(service ?? new FakeTechnicalNoteQueryService(detail));
        Services.AddSingleton<ICurrentUser>(signed ? FakeCurrentUser.Signed() : FakeCurrentUser.Anonymous());
        Services.AddSingleton<INoteReviewActions>(_actions);
        Services.AddSingleton<ITrackingActions>(_trackingActions);
        Services.AddSingleton<TimeProvider>(TimeProvider.System);
        Services.AddSingleton<AuthenticationStateProvider>(new FakeAuthenticationStateProvider(signed ? FakeCurrentUser.Signed().UserId : null));
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/notas/{NoteDetailTestData.NoteId}{query}");
        return Render<NoteDetail>(parameters => parameters.Add(p => p.Id, NoteDetailTestData.NoteId));
    }

    // ---------- Meu acompanhamento (T-501) ----------

    [Fact]
    public void Tracking_Signed_ShowsCardWithCurrentStatusFromTheDetail()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(
            NoteDetailTestData.Detail(tracking: new PersonalTrackingDto(TrackingStatus.InProgress, true, [])), signed: true);

        Assert.Contains("Meu acompanhamento", cut.Find(".tracking").TextContent);
        Assert.True(cut.Find("input.tracking__input[value=InProgress]").HasAttribute("checked"));
        Assert.Contains("Visível só para você", cut.Find(".tracking").TextContent);
    }

    [Fact]
    public void Tracking_SignedWithoutTracking_StartsAsNotStarted()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail(), signed: true);

        Assert.True(cut.Find("input.tracking__input[value=NotStarted]").HasAttribute("checked"));
    }

    [Fact]
    public void Tracking_Anonymous_HasNoCard()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail());

        Assert.Empty(cut.FindAll(".tracking"));
        Assert.DoesNotContain("Meu acompanhamento", cut.Markup);
    }

    [Fact]
    public void Annotations_Signed_ShowsComposerAndTheUsersAnnotationsNewestFirst()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        PersonalTrackingDto tracking = new(TrackingStatus.NotStarted, true,
        [
            new AnnotationDto(Guid.NewGuid(), "mais nova", now.AddMinutes(-2)),
            new AnnotationDto(Guid.NewGuid(), "mais antiga", now.AddHours(-3)),
        ]);

        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail(tracking: tracking), signed: true);

        Assert.NotNull(cut.Find(".tracking textarea"));
        Assert.Equal(["mais nova", "mais antiga"], cut.FindAll(".annotation__text").Select(e => e.TextContent.Trim()));
    }

    [Fact]
    public void Annotations_Anonymous_HasNoComposer()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail());

        Assert.Empty(cut.FindAll("textarea"));
        Assert.Empty(cut.FindAll(".annotation"));
    }

    // ---------- Cabeçalho ----------

    [Fact]
    public void Header_ShowsCategoryTitleStatusAndPdfButton()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail());

        Assert.Equal("Nota Técnica 2026.004 v1.10 – Publicada em 01/10/2026", cut.Find("h1").TextContent.Trim());
        Assert.Contains("Ajustes no layout do documento", cut.Find(".page-header__subtitle").TextContent);
        Assert.Contains("CT-e", cut.Find(".note-detail__category").TextContent);
        Assert.Contains("Analisada", cut.Find(".note-detail__analysis").TextContent);
        Assert.Contains("Impacto alto", cut.Find(".note-detail__impact").TextContent);
        Assert.Equal("/notas", cut.Find("a.note-detail__back").GetAttribute("href"));
    }

    [Fact]
    public void PdfButton_OpensInNewTabWithSafeRel()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail());

        IElement pdf = cut.Find("a.note-detail__pdf");
        Assert.Equal("https://portal.exemplo.gov.br/nt.pdf", pdf.GetAttribute("href"));
        Assert.Equal("_blank", pdf.GetAttribute("target"));
        Assert.Equal("noopener noreferrer", pdf.GetAttribute("rel"));
        Assert.Contains("Abrir PDF", pdf.TextContent);
    }

    [Fact]
    public void PdfButton_WithUnsafeScheme_IsNotRendered()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail(pdfUrl: new Uri("javascript:alert(1)")));

        Assert.Empty(cut.FindAll("a.note-detail__pdf"));
    }

    [Fact]
    public void RequiresMilestoneReview_ShowsProminentBadgeAndExplanation()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail(requiresReview: true));

        Assert.Contains("Datas em revisão", cut.Find(".note-detail__review").TextContent);
        Assert.Contains("versão anterior", cut.Find(".note-detail__review-alert").TextContent);
    }

    [Fact]
    public void WithoutMilestoneReview_NoReviewBadge()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail());

        Assert.Empty(cut.FindAll(".note-detail__review"));
        Assert.Empty(cut.FindAll(".note-detail__review-alert"));
    }

    // ---------- Versões ----------

    [Fact]
    public void VersionSelector_ListsVersionsWithLinksAndMarksLatest()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail());

        IReadOnlyList<IElement> links = cut.FindAll("a.version-selector__link");
        Assert.Equal(2, links.Count);
        Assert.Contains("v1.10", links[0].TextContent);
        Assert.Contains("mais recente", links[0].TextContent);
        Assert.Equal("true", links[0].GetAttribute("aria-current"));
        Assert.Contains("v1.00", links[1].TextContent);
        Assert.Contains("substituída", links[1].TextContent);
        Assert.Equal($"/notas/{NoteDetailTestData.NoteId}?versao={NoteDetailTestData.OldVersionId}", links[1].GetAttribute("href"));
        Assert.Null(links[1].GetAttribute("aria-current"));
    }

    [Fact]
    public void OldVersionSelected_PassesVersionToQueryAndShowsSupersededBadge()
    {
        var service = new FakeTechnicalNoteQueryService(NoteDetailTestData.Detail(isLatest: false));
        IRenderedComponent<NoteDetail> cut = RenderPage(null, service: service, query: $"?versao={NoteDetailTestData.OldVersionId}");

        Assert.Equal(NoteDetailTestData.OldVersionId, service.LastVersionId);
        Assert.Contains("Substituída", cut.Find(".note-detail__superseded").TextContent);
        Assert.Contains("v1.00", cut.Find("h1").TextContent);
    }

    [Fact]
    public void InvalidVersionQuery_ShowsNotFound()
    {
        var service = new FakeTechnicalNoteQueryService(NoteDetailTestData.Detail());
        IRenderedComponent<NoteDetail> cut = RenderPage(null, service: service, query: "?versao=nao-e-guid");

        Assert.Contains("Página não encontrada", cut.Find("h1").TextContent);
        Assert.Equal(0, service.Calls);
    }

    // ---------- Cartões de data ----------

    [Fact]
    public void KeyDates_ShowThreeTilesWithDatesAndCountdown()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail());

        IReadOnlyList<IElement> tiles = cut.FindAll(".date-tile");
        Assert.Equal(3, tiles.Count);

        Assert.Contains("Homologação", tiles[0].TextContent);
        Assert.Contains("13/10/2026", tiles[0].TextContent);
        Assert.Contains("em 5 dias", tiles[0].TextContent);
        Assert.Equal("2026-10-13", tiles[0].QuerySelector("time")!.GetAttribute("datetime"));

        Assert.Contains("Produção", tiles[1].TextContent);
        Assert.Contains("16/11/2026", tiles[1].TextContent);
        Assert.Contains("em 39 dias", tiles[1].TextContent);

        Assert.Contains("Obrigatoriedade", tiles[2].TextContent);
        Assert.Contains("date-tile--empty", tiles[2].ClassList);
        Assert.Contains("—", tiles[2].TextContent);
    }

    // ---------- Abas ----------

    [Fact]
    public void Tabs_AreLinksByUrlAndResumoIsDefault()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail());

        IElement nav = cut.Find("nav.note-detail__tabs");
        Assert.Equal("Seções da análise", nav.GetAttribute("aria-label"));
        Assert.Null(nav.GetAttribute("role"));
        Assert.Empty(cut.FindAll("[role=tab], [role=tablist], [role=tabpanel], [aria-selected]"));
        IReadOnlyList<IElement> tabs = cut.FindAll("nav.note-detail__tabs a");
        Assert.Equal(3, tabs.Count);
        Assert.Equal($"/notas/{NoteDetailTestData.NoteId}", tabs[0].GetAttribute("href"));
        Assert.Equal($"/notas/{NoteDetailTestData.NoteId}?aba=dev", tabs[1].GetAttribute("href"));
        Assert.Equal($"/notas/{NoteDetailTestData.NoteId}?aba=docs", tabs[2].GetAttribute("href"));
        Assert.Equal("page", tabs[0].GetAttribute("aria-current"));
        Assert.Null(tabs[1].GetAttribute("aria-current"));
    }

    [Fact]
    public void Tabs_KeepRequestedVersionInLinks()
    {
        var service = new FakeTechnicalNoteQueryService(NoteDetailTestData.Detail(isLatest: false));
        IRenderedComponent<NoteDetail> cut = RenderPage(null, service: service, query: $"?versao={NoteDetailTestData.OldVersionId}");

        IElement dev = cut.FindAll("nav.note-detail__tabs a")[1];
        Assert.Equal($"/notas/{NoteDetailTestData.NoteId}?aba=dev&versao={NoteDetailTestData.OldVersionId}", dev.GetAttribute("href"));
    }

    [Fact]
    public void SummaryTab_ShowsSummaryObjectiveImpactAndKeyPoints()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail());

        string text = cut.Find(".note-detail__panel").TextContent;
        Assert.Contains("Resumo em poucas palavras da nota.", text);
        Assert.Contains("Objetivo da nota técnica.", text);
        Assert.Contains("Impacto alto", text);
        Assert.Contains("Justificativa do impacto alto.", text);
        Assert.Equal(2, cut.FindAll(".note-detail__key-points li").Count);
    }

    [Fact]
    public void SummaryTab_Milestones_ShowSourceExcerptPageAndCorrectedBadge()
    {
        MilestoneDetailDto milestone = NoteDetailTestData.Milestone(corrected: true, page: 7, excerpt: "Texto do PDF aqui.");
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail(milestones: [milestone]));

        IElement item = cut.Find("li.milestone-item");
        Assert.Contains("13/10/2026", item.TextContent);
        Assert.Contains("Homologação", item.TextContent);
        Assert.Contains("Descrição do marco.", item.TextContent);
        Assert.Contains("em 5 dias", item.TextContent);
        Assert.Contains("Corrigido à mão", item.QuerySelector(".milestone-item__corrected")!.TextContent);
        Assert.Contains("Texto do PDF aqui.", item.QuerySelector("details blockquote")!.TextContent);
        Assert.Contains("7", item.QuerySelector(".milestone-item__page")!.TextContent);
    }

    [Fact]
    public void SummaryTab_SupersededMilestone_IsLabelledAndNeverShownAsCurrent()
    {
        MilestoneDetailDto current = NoteDetailTestData.Milestone(description: "Marco vigente.");
        MilestoneDetailDto old = NoteDetailTestData.Milestone(
            MilestoneType.Production, new DateOnly(2026, 9, 1), -30, effective: false, description: "Marco antigo.");
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail(milestones: [current, old]));

        IElement superseded = cut.Find("li.milestone-item--superseded");
        Assert.Contains("Marco antigo.", superseded.TextContent);
        Assert.Contains("substituído", superseded.QuerySelector(".milestone-item__superseded")!.TextContent);
        Assert.Empty(superseded.QuerySelectorAll(".milestone-item__countdown"));

        IElement vigent = cut.FindAll("li.milestone-item").Single(item => !item.ClassList.Contains("milestone-item--superseded"));
        Assert.Contains("Marco vigente.", vigent.TextContent);
        Assert.DoesNotContain("substituído", vigent.TextContent);
    }

    [Fact]
    public void DeveloperTab_GroupsChangesByKindWithMonospaceElements()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail(), query: "?aba=dev");

        Assert.Equal("page", cut.FindAll("nav.note-detail__tabs a")[1].GetAttribute("aria-current"));
        Assert.Contains("Visão geral técnica.", cut.Find(".note-detail__panel").TextContent);

        IReadOnlyList<IElement> groups = cut.FindAll(".dev-tab__group");
        Assert.Equal(2, groups.Count);
        Assert.Contains("Campos", groups[0].QuerySelector("h3")!.TextContent);
        Assert.Equal(2, groups[0].QuerySelectorAll("li").Length);
        Assert.Equal("vTotTrib", groups[0].QuerySelector("code.dev-tab__element")!.TextContent);
        Assert.Contains("Regras de validação", groups[1].QuerySelector("h3")!.TextContent);
    }

    [Fact]
    public void DeveloperTab_NeverRendersHtmlFromAi()
    {
        var developer = new DeveloperAnalysis(
            "<img src=x onerror=alert(1)>",
            [new DeveloperChange(DeveloperChangeKind.Field, "<b>campo</b>", "<script>alert(1)</script>")]);
        IRenderedComponent<NoteDetail> cut = RenderPage(
            NoteDetailTestData.Detail(content: NoteDetailTestData.Content(developer: developer)), query: "?aba=dev");

        Assert.Empty(cut.FindAll(".note-detail__panel img"));
        Assert.Empty(cut.FindAll(".note-detail__panel script"));
        Assert.Empty(cut.FindAll(".note-detail__panel b"));
        Assert.Contains("<script>alert(1)</script>", cut.Find(".note-detail__panel").TextContent);
    }

    [Fact]
    public void DocumentationTab_ShowsOnlyHttpLinksWithSafeRel()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(
            NoteDetailTestData.Detail(content: NoteDetailTestData.Content(documentation:
            [
                new DocumentationReference("Manual", "Descrição", new Uri("https://exemplo.gov.br/manual")),
                new DocumentationReference("Perigoso", null, new Uri("javascript:alert(1)")),
                new DocumentationReference("Arquivo", null, new Uri("ftp://exemplo.gov.br/arquivo")),
                new DocumentationReference("Sem endereço", null, null),
            ])),
            query: "?aba=docs");

        IReadOnlyList<IElement> links = cut.FindAll("a.docs-tab__link");
        IElement link = Assert.Single(links);
        Assert.Equal("https://exemplo.gov.br/manual", link.GetAttribute("href"));
        Assert.Equal("noopener noreferrer", link.GetAttribute("rel"));
        Assert.Equal("_blank", link.GetAttribute("target"));

        string text = cut.Find(".note-detail__panel").TextContent;
        Assert.Contains("Perigoso", text);
        Assert.Contains("Sem endereço", text);
    }

    [Fact]
    public void DocumentationTab_ShowsHashVersionHistoryAndAnalysisInfo()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail(), query: "?aba=docs");

        string text = cut.Find(".note-detail__panel").TextContent;
        Assert.Contains("ab12cd34", text);
        Assert.Contains("gemini-2.5-flash", text);
        Assert.Contains("v1.10", text);
        Assert.Contains("v1.00", text);
    }

    [Fact]
    public void UnknownTab_FallsBackToResumo()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail(), query: "?aba=qualquer");

        Assert.Equal("page", cut.FindAll("nav.note-detail__tabs a")[0].GetAttribute("aria-current"));
    }

    // ---------- Estados da análise ----------

    [Theory]
    [InlineData(AnalysisStatus.Pending)]
    [InlineData(AnalysisStatus.InProgress)]
    public void PendingOrInProgress_ExplainsItWillBeAnalysed(AnalysisStatus status)
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(
            NoteDetailTestData.Detail(status: status, withAnalysis: false, milestones: []), signed: true);

        Assert.Contains("será analisada", cut.Find(".note-detail__state").TextContent);
        Assert.Empty(cut.FindAll(".note-detail__requeue"));
    }

    [Fact]
    public void Failed_ShowsMessageAndRequeueButtonForSignedUser()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(
            NoteDetailTestData.Detail(status: AnalysisStatus.Failed, withAnalysis: false, milestones: []), signed: true);

        Assert.Contains("falhou", cut.Find(".note-detail__state").TextContent);
        cut.Find("button.note-detail__requeue").Click();

        Assert.Equal([NoteDetailTestData.LatestVersionId], _actions.Requeued);
    }

    [Fact]
    public void Failed_Anonymous_HasNoRequeueButton()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(
            NoteDetailTestData.Detail(status: AnalysisStatus.Failed, withAnalysis: false, milestones: []));

        Assert.Contains("falhou", cut.Find(".note-detail__state").TextContent);
        Assert.Empty(cut.FindAll(".note-detail__requeue"));
    }

    [Fact]
    public void Failed_RequeueError_ShowsMessageAndDoesNotReload()
    {
        _actions.Failure = new DomainException("Só uma versão com análise que falhou volta para a fila.");
        IRenderedComponent<NoteDetail> cut = RenderPage(
            NoteDetailTestData.Detail(status: AnalysisStatus.Failed, withAnalysis: false, milestones: []), signed: true);

        cut.Find("button.note-detail__requeue").Click();

        Assert.Contains("volta para a fila", cut.Find(".review-actions__error").TextContent);
    }

    [Fact]
    public void CompletedWithoutReadableContent_ShowsNoContentMessage()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail(withContent: false));

        Assert.Contains("não está disponível", cut.Find(".note-detail__state").TextContent);
    }

    // ---------- Revisão de marcos (T-304) ----------

    [Fact]
    public void Anonymous_SeesNoEditActions()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail(
            requiresReview: true,
            content: NoteDetailTestData.Content(unverified: [NoteDetailTestData.Unverified()])));

        Assert.Empty(cut.FindAll(".unverified"));
        Assert.Empty(cut.FindAll("button.unverified__promote"));
        Assert.Empty(cut.FindAll("button.milestone-item__correct"));
        Assert.Empty(cut.FindAll("button.note-detail__conclude"));
    }

    [Fact]
    public void Signed_ListsUnverifiedMilestonesWithPromoteButton()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(
            NoteDetailTestData.Detail(content: NoteDetailTestData.Content(unverified:
            [
                NoteDetailTestData.Unverified("Marco A"),
                NoteDetailTestData.Unverified("Marco B", promotedId: Guid.NewGuid()),
            ])),
            signed: true);

        IReadOnlyList<IElement> items = cut.FindAll("li.unverified__item");
        Assert.Equal(2, items.Count);
        Assert.Contains("Marco A", items[0].TextContent);
        Assert.Contains("Trecho citado pela IA.", items[0].TextContent);
        Assert.NotNull(items[0].QuerySelector("button.unverified__promote"));
        Assert.Contains("promovido", items[1].QuerySelector(".unverified__promoted")!.TextContent);
        Assert.Null(items[1].QuerySelector("button.unverified__promote"));
    }

    [Fact]
    public void Promote_OpensDialogPrefilledWithUnverifiedData()
    {
        IRenderedComponent<NoteDetail> cut = RenderUnverified();

        cut.Find("button.unverified__promote").Click();

        IElement dialog = cut.Find("[role=dialog]");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        Assert.Equal("2026-12-01", cut.Find("#correction-date").GetAttribute("value"));
        Assert.Equal("Production", cut.Find("#correction-type").GetAttribute("value"));
        Assert.Equal("Marco que a IA não comprovou no PDF.", cut.Find("#correction-description").GetAttribute("value"));
    }

    [Fact]
    public void Promote_WithBlankDescription_ShowsValidationAndDoesNotCall()
    {
        IRenderedComponent<NoteDetail> cut = RenderUnverified();
        cut.Find("button.unverified__promote").Click();

        cut.Find("#correction-description").Change("   ");
        cut.Find("form.correction-dialog__form").Submit();

        Assert.Contains("descrição", cut.Find(".correction-dialog__field-error").TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_actions.Promotions);
    }

    [Fact]
    public void Promote_WithoutDate_ShowsValidationAndDoesNotCall()
    {
        IRenderedComponent<NoteDetail> cut = RenderUnverified();
        cut.Find("button.unverified__promote").Click();

        cut.Find("#correction-date").Change("");
        cut.Find("form.correction-dialog__form").Submit();

        Assert.Contains("data", cut.Find(".correction-dialog__field-error").TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_actions.Promotions);
    }

    [Fact]
    public void Promote_Submit_CallsServiceWithAnalysisIdIndexAndEditedValues_ThenReloads()
    {
        IRenderedComponent<NoteDetail> cut = RenderUnverified(
            NoteDetailTestData.Unverified("Primeiro"), NoteDetailTestData.Unverified("Segundo"));
        cut.FindAll("button.unverified__promote")[1].Click();

        cut.Find("#correction-date").Change("2026-12-15");
        cut.Find("#correction-type").Change("Mandatory");
        cut.Find("#correction-description").Change("Descrição corrigida");
        cut.Find("form.correction-dialog__form").Submit();

        PromoteUnverifiedMilestoneCommand command = Assert.Single(_actions.Promotions);
        Assert.Equal(NoteDetailTestData.LatestVersionId, command.NoteVersionId);
        Assert.Equal(NoteDetailTestData.AnalysisId, command.AnalysisId);
        Assert.Equal(1, command.UnverifiedIndex);
        Assert.Equal(new DateOnly(2026, 12, 15), command.Date);
        Assert.Equal(MilestoneType.Mandatory, command.Type);
        Assert.Equal("Descrição corrigida", command.Description);

        // Recarrega a página inteira para buscar os dados atualizados
        Assert.True(Services.GetRequiredService<NavigationManager>() is Bunit.TestDoubles.BunitNavigationManager nav
            && nav.History.Any(entry => entry.Options.ForceLoad));
    }

    [Fact]
    public void Promote_ButtonsAreDisabledWhileSubmitting()
    {
        var gate = new TaskCompletionSource();
        _actions.Gate = gate.Task;
        IRenderedComponent<NoteDetail> cut = RenderUnverified();
        cut.Find("button.unverified__promote").Click();

        cut.Find("form.correction-dialog__form").Submit();

        Assert.True(cut.Find("button.correction-dialog__submit").HasAttribute("disabled"));
        Assert.True(cut.Find("button.unverified__promote").HasAttribute("disabled"));

        // Segundo envio enquanto o primeiro não terminou não chama de novo
        cut.Find("form.correction-dialog__form").Submit();
        gate.SetResult();
        cut.WaitForAssertion(() => Assert.Single(_actions.Promotions));
    }

    [Fact]
    public void Promote_Conflict_ShowsMessageInDialogAndKeepsItOpen()
    {
        _actions.Failure = new ConflictException(ConflictMessages.UnverifiedMilestonePromoted, ConflictReason.Outdated);
        IRenderedComponent<NoteDetail> cut = RenderUnverified();
        cut.Find("button.unverified__promote").Click();

        cut.Find("form.correction-dialog__form").Submit();

        string error = cut.Find(".correction-dialog__error").TextContent;
        Assert.Contains("já foi promovido", error);
        Assert.Contains("Recarregue", error);
        Assert.NotNull(cut.Find("[role=dialog]"));
        Assert.False(cut.Find("button.correction-dialog__submit").HasAttribute("disabled"));
    }

    [Fact]
    public void Dialog_Cancel_ClosesWithoutCalling()
    {
        IRenderedComponent<NoteDetail> cut = RenderUnverified();
        cut.Find("button.unverified__promote").Click();

        cut.Find("button.correction-dialog__cancel").Click();

        Assert.Empty(cut.FindAll("[role=dialog]"));
        Assert.Empty(_actions.Promotions);
    }

    [Fact]
    public void Correct_OnEffectiveMilestone_CallsCorrectMilestone()
    {
        Guid milestoneId = Guid.NewGuid();
        IRenderedComponent<NoteDetail> cut = RenderPage(
            NoteDetailTestData.Detail(milestones: [NoteDetailTestData.Milestone(id: milestoneId)]), signed: true);

        cut.Find("button.milestone-item__correct").Click();
        Assert.Equal("2026-10-13", cut.Find("#correction-date").GetAttribute("value"));
        cut.Find("#correction-description").Change("Nova descrição");
        cut.Find("form.correction-dialog__form").Submit();

        CorrectMilestoneCommand command = Assert.Single(_actions.Corrections);
        Assert.Equal(milestoneId, command.MilestoneId);
        Assert.Equal(new DateOnly(2026, 10, 13), command.Date);
        Assert.Equal(MilestoneType.Homologation, command.Type);
        Assert.Equal("Nova descrição", command.Description);
    }

    [Fact]
    public void Correct_IsNotOfferedForSupersededMilestones()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(
            NoteDetailTestData.Detail(milestones: [NoteDetailTestData.Milestone(effective: false, daysUntil: -3)]), signed: true);

        Assert.Empty(cut.FindAll("button.milestone-item__correct"));
    }

    [Fact]
    public void ConcludeReview_RequiresConfirmationThenCallsService()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail(requiresReview: true), signed: true);

        cut.Find("button.note-detail__conclude").Click();
        Assert.Empty(_actions.Concluded);

        cut.Find("button.note-detail__conclude-confirm").Click();
        Assert.Equal([NoteDetailTestData.LatestVersionId], _actions.Concluded);
    }

    [Fact]
    public void ConcludeReview_CancelDoesNotCall()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail(requiresReview: true), signed: true);

        cut.Find("button.note-detail__conclude").Click();
        cut.Find("button.note-detail__conclude-cancel").Click();

        Assert.Empty(_actions.Concluded);
        Assert.NotNull(cut.Find("button.note-detail__conclude"));
    }

    [Fact]
    public void ConcludeReview_IsNotOfferedWithoutPendingReview()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail(), signed: true);

        Assert.Empty(cut.FindAll("button.note-detail__conclude"));
    }

    // ---------- 404 e erro ----------

    [Fact]
    public void UnknownNote_ShowsNotFoundBlock()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(null);

        Assert.Contains("Página não encontrada", cut.Find("h1").TextContent);
        Assert.Empty(cut.FindAll("nav.note-detail__tabs"));
    }

    [Fact]
    public void ServiceFailure_ShowsFriendlyErrorBlock()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(null, service: FakeTechnicalNoteQueryService.Failing());

        IElement alert = cut.Find("[role=alert]");
        Assert.Contains("Não foi possível carregar", alert.TextContent);
        Assert.DoesNotContain("falha simulada", cut.Markup);
    }

    [Fact]
    public void SignedUser_PassesUserIdToQuery()
    {
        var service = new FakeTechnicalNoteQueryService(NoteDetailTestData.Detail());
        RenderPage(null, signed: true, service: service);

        Assert.Equal(FakeCurrentUser.Signed().UserId, service.LastUserId);
        Assert.Equal(NoteDetailTestData.NoteId, service.LastNoteId);
    }

    private IRenderedComponent<NoteDetail> RenderUnverified(params UnverifiedMilestone[] items) =>
        RenderPage(
            NoteDetailTestData.Detail(content: NoteDetailTestData.Content(unverified: items.Length == 0 ? [NoteDetailTestData.Unverified()] : items)),
            signed: true);

    // F-002: NT conjunta com link para a mesma NT no outro portal
    [Fact]
    public void AlsoPublishedIn_ShowsTheOtherCategoriesWithLinks()
    {
        Guid relatedId = Guid.NewGuid();
        TechnicalNoteDetailDto detail = NoteDetailTestData.Detail() with
        {
            AlsoPublishedIn = [new RelatedNoteDto(relatedId, "NTC 2025.001", new CategoryDto(Guid.NewGuid(), "NFE", "NF-e/NFC-e"))],
        };

        IRenderedComponent<NoteDetail> cut = RenderPage(detail, signed: true);

        AngleSharp.Dom.IElement line = cut.Find(".note-detail__also-published");
        Assert.Contains("Também publicada em", line.TextContent);
        Assert.Equal($"notas/{relatedId}", line.QuerySelector("a")!.GetAttribute("href"));
    }

    [Fact]
    public void AlsoPublishedIn_Empty_ShowsNothing()
    {
        IRenderedComponent<NoteDetail> cut = RenderPage(NoteDetailTestData.Detail(), signed: true);

        Assert.Empty(cut.FindAll(".note-detail__also-published"));
    }
}
