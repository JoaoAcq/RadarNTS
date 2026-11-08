using AngleSharp.Dom;
using Bunit;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Domain.Enums;
using NtRadar.Web.Components.Notes;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Notes;

// Card de publicação do Radar: categoria, impacto, status da análise, título, resumo, próximo prazo e link
public class NoteCardTests : BunitContext
{
    private IRenderedComponent<NoteCard> RenderCard(TechnicalNoteListItemDto note) =>
        Render<NoteCard>(parameters => parameters.Add(p => p.Note, note));

    [Fact]
    public void Title_HasNumberVersionAndPublishedDate_AndLinksToDetail()
    {
        Guid id = Guid.NewGuid();
        IRenderedComponent<NoteCard> cut = RenderCard(RadarTestData.Note(id: id));

        IElement link = cut.Find("h3.note-card__title a");
        Assert.Equal("Nota Técnica 2026.004 v1.00 – Publicada em 01/10/2026", link.TextContent.Trim());
        Assert.Equal($"/notas/{id}", link.GetAttribute("href"));
        Assert.Equal("2026-10-01", cut.Find("h3 time").GetAttribute("datetime"));
    }

    [Fact]
    public void Title_WithoutVersion_OmitsVersion()
    {
        IRenderedComponent<NoteCard> cut = RenderCard(RadarTestData.Note(version: null));

        Assert.StartsWith("Nota Técnica 2026.004 – Publicada em", cut.Find("h3 a").TextContent.Trim());
    }

    [Fact]
    public void ShowsCategoryChipAndNoteTitle()
    {
        IRenderedComponent<NoteCard> cut = RenderCard(RadarTestData.Note(category: RadarTestData.NfeCategory));

        Assert.Equal("NF-e/NFC-e", cut.Find(".note-card__category").TextContent.Trim());
        Assert.Equal("Título da NT 2026.004", cut.Find(".note-card__subject").TextContent.Trim());
    }

    [Theory]
    [InlineData(ImpactLevel.High, "Impacto alto", "badge--danger")]
    [InlineData(ImpactLevel.Medium, "Impacto médio", "badge--warning")]
    [InlineData(ImpactLevel.Low, "Impacto baixo", "badge--success")]
    public void ImpactBadge_ShowsLabelAndTone(ImpactLevel impact, string text, string toneClass)
    {
        IRenderedComponent<NoteCard> cut = RenderCard(RadarTestData.Note(impact: impact));

        IElement badge = cut.Find(".note-card__impact");
        Assert.Equal(text, badge.TextContent.Trim());
        Assert.Contains(toneClass, badge.ClassList);
        Assert.NotNull(badge.QuerySelector("svg"));
    }

    [Fact]
    public void WithoutImpact_HidesImpactBadge()
    {
        IRenderedComponent<NoteCard> cut = RenderCard(RadarTestData.Note(impact: null, status: AnalysisStatus.Pending, summary: null));

        Assert.Empty(cut.FindAll(".note-card__impact"));
    }

    [Theory]
    [InlineData(AnalysisStatus.Completed, "Analisada", "badge--success")]
    [InlineData(AnalysisStatus.InProgress, "Analisando", "badge--info")]
    [InlineData(AnalysisStatus.Pending, "Na fila", "badge--neutral")]
    [InlineData(AnalysisStatus.Failed, "Falhou", "badge--danger")]
    public void AnalysisBadge_ShowsLabelAndTone(AnalysisStatus status, string text, string toneClass)
    {
        IRenderedComponent<NoteCard> cut = RenderCard(RadarTestData.Note(status: status));

        IElement badge = cut.Find(".note-card__analysis");
        Assert.Equal(text, badge.TextContent.Trim());
        Assert.Contains(toneClass, badge.ClassList);
    }

    [Fact]
    public void RequiresMilestoneReview_ShowsReviewBadge()
    {
        IRenderedComponent<NoteCard> cut = RenderCard(RadarTestData.Note(requiresReview: true));

        IElement badge = cut.Find(".note-card__review");
        Assert.Equal("Datas em revisão", badge.TextContent.Trim());
        Assert.Contains("badge--warning", badge.ClassList);
    }

    [Fact]
    public void WithoutReview_HidesReviewBadge() =>
        Assert.Empty(RenderCard(RadarTestData.Note()).FindAll(".note-card__review"));

    [Fact]
    public void Summary_IsShown_OrFallsBackByStatus()
    {
        Assert.Equal("Resumo curto da nota técnica.", RenderCard(RadarTestData.Note()).Find(".note-card__summary").TextContent.Trim());

        string pending = RenderCard(RadarTestData.Note(status: AnalysisStatus.Pending, impact: null, summary: null))
            .Find(".note-card__summary").TextContent.Trim();
        Assert.Equal("A análise desta nota ainda não está disponível.", pending);

        string failed = RenderCard(RadarTestData.Note(status: AnalysisStatus.Failed, impact: null, summary: null))
            .Find(".note-card__summary").TextContent.Trim();
        Assert.Contains("A próxima coleta tenta de novo", failed);
    }

    [Fact]
    public void NextMilestone_ShowsTypeDateAndCountdown()
    {
        var next = new NextMilestoneDto(new DateOnly(2026, 10, 13), MilestoneType.Homologation, "Descrição", 5);
        IRenderedComponent<NoteCard> cut = RenderCard(RadarTestData.Note(next: next));

        IElement deadline = cut.Find(".note-card__deadline");
        Assert.Contains("Homologação", deadline.TextContent);
        Assert.Equal("13/10/2026", deadline.QuerySelector("time")!.TextContent.Trim());
        Assert.Equal("2026-10-13", deadline.QuerySelector("time")!.GetAttribute("datetime"));
        IElement countdown = cut.Find(".note-card__countdown");
        Assert.Equal("em 5 dias", countdown.TextContent.Trim());
        Assert.Contains("badge--danger", countdown.ClassList);
    }

    [Theory]
    [InlineData(0, "hoje", "badge--danger")]
    [InlineData(20, "em 20 dias", "badge--warning")]
    [InlineData(45, "em 45 dias", "badge--neutral")]
    public void NextMilestone_CountdownToneFollowsUrgency(int days, string text, string toneClass)
    {
        var next = new NextMilestoneDto(new DateOnly(2026, 10, 8).AddDays(days), MilestoneType.Production, "Descrição", days);
        IRenderedComponent<NoteCard> cut = RenderCard(RadarTestData.Note(next: next));

        IElement countdown = cut.Find(".note-card__countdown");
        Assert.Equal(text, countdown.TextContent.Trim());
        Assert.Contains(toneClass, countdown.ClassList);
    }

    [Fact]
    public void WithoutNextMilestone_SaysSo()
    {
        IRenderedComponent<NoteCard> cut = RenderCard(RadarTestData.Note(next: null));

        Assert.Empty(cut.FindAll(".note-card__deadline"));
        Assert.Equal("Sem prazos futuros", cut.Find(".note-card__no-deadline").TextContent.Trim());
    }

    [Fact]
    public void Tracking_ShownOnlyWhenRequested()
    {
        TechnicalNoteListItemDto note = RadarTestData.Note() with { TrackingStatus = TrackingStatus.InProgress };

        IRenderedComponent<NoteCard> hidden = RenderCard(note);
        IRenderedComponent<NoteCard> shown = Render<NoteCard>(p => p.Add(c => c.Note, note).Add(c => c.ShowTracking, true));

        Assert.Empty(hidden.FindAll(".note-card__tracking"));
        Assert.Contains("Em implementação", shown.Find(".note-card__tracking").TextContent);
    }
}
