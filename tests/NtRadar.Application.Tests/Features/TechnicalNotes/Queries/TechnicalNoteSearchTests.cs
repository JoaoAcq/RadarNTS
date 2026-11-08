using Microsoft.Extensions.Time.Testing;
using NtRadar.Application.Common;
using NtRadar.Application.Features.Analysis;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Application.Tests.Fakes;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Application.Tests.Features.TechnicalNotes.Queries;

// Busca de NTs (T-407/T-403): critérios normalizados para o repositório, página com total, conteúdo da análise
// resumido e próximo marco vigente calculado em memória (MilestoneTimeline) no fuso de Brasília
public sealed class TechnicalNoteSearchTests
{
    // 02:30 UTC de 23/10 = 23:30 de 22/10 em Brasília: "hoje" é 22/10
    private static readonly DateOnly Today = new(2026, 10, 22);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 10, 23, 2, 30, 0, TimeSpan.Zero));
    private readonly FakeNoteReadRepository _repository = new();

    private TechnicalNoteQueryService CreateService() => new(_repository, _time);

    internal static NoteListRow Row(NoteFixture fixture, NoteVersion version, string? content = null, ImpactLevel? impact = null, TrackingStatus? tracking = null)
    {
        return new NoteListRow(
            fixture.Note.Id,
            fixture.Note.Number,
            fixture.Note.Title,
            fixture.Category.Id,
            fixture.Category.Code,
            fixture.Category.Name,
            version.Id,
            version.Version,
            version.PublishedOn,
            version.AnalysisStatus,
            version.RequiresMilestoneReview,
            impact,
            content,
            tracking,
            fixture.Versions.Count);
    }

    internal static string Content(string headline = "Manchete", string summary = "Resumo curto.")
    {
        return NoteAnalysisContentJson.Serialize(new NoteAnalysisContent(
            headline,
            summary,
            "Objetivo",
            ImpactLevel.High,
            null,
            ["Ponto"],
            [],
            DeveloperAnalysis.Empty,
            []));
    }

    [Fact]
    public async Task Search_NormalizesCriteriaForTheRepository()
    {
        Guid userId = Guid.NewGuid();

        await CreateService().SearchTechnicalNotesAsync(new TechnicalNoteSearchQuery
        {
            Text = "  Leiaute NF-e  ",
            CategoryCodes = [" nfe", "cte ", ""],
            Impact = ImpactLevel.High,
            AnalysisStatus = AnalysisStatus.Completed,
            TrackingStatus = TrackingStatus.InProgress,
            UserId = userId,
            Order = TechnicalNoteOrder.Number,
            Page = 3,
            PageSize = 10,
        });

        NoteSearchCriteria criteria = Assert.Single(_repository.SearchCalls);
        Assert.Equal("leiaute nf-e", criteria.Text);
        Assert.Equal(["NFE", "CTE"], criteria.CategoryCodes);
        Assert.Equal(ImpactLevel.High, criteria.Impact);
        Assert.Equal(AnalysisStatus.Completed, criteria.AnalysisStatus);
        Assert.Equal(TrackingStatus.InProgress, criteria.TrackingStatus);
        Assert.Equal(userId, criteria.UserId);
        Assert.Equal(TechnicalNoteOrder.Number, criteria.Order);
        Assert.Equal(20, criteria.Skip);
        Assert.Equal(10, criteria.Take);
    }

    [Theory]
    [InlineData(0, 0, 1, 1)]
    [InlineData(-5, 500, 1, TechnicalNoteSearchQuery.MaxPageSize)]
    [InlineData(2, 20, 2, 20)]
    [InlineData(int.MaxValue, 100, TechnicalNoteSearchQuery.MaxPage, 100)]
    public async Task Search_ClampsPageAndPageSize(int page, int pageSize, int expectedPage, int expectedPageSize)
    {
        PagedResult<TechnicalNoteListItemDto> result = await CreateService().SearchTechnicalNotesAsync(new TechnicalNoteSearchQuery { Page = page, PageSize = pageSize });

        NoteSearchCriteria criteria = Assert.Single(_repository.SearchCalls);
        Assert.Equal((expectedPage - 1) * expectedPageSize, criteria.Skip);
        Assert.True(criteria.Skip >= 0);
        Assert.Equal(expectedPageSize, criteria.Take);
        Assert.Equal(expectedPage, result.Page);
        Assert.Equal(expectedPageSize, result.PageSize);
    }

    [Fact]
    public async Task Search_BlankTextAndNoCategories_MeanNoFilter_AndLongTextIsCut()
    {
        await CreateService().SearchTechnicalNotesAsync(new TechnicalNoteSearchQuery { Text = "   " });
        await CreateService().SearchTechnicalNotesAsync(new TechnicalNoteSearchQuery { Text = new string('a', 300) });

        Assert.Null(_repository.SearchCalls[0].Text);
        Assert.Empty(_repository.SearchCalls[0].CategoryCodes);
        Assert.Equal(TechnicalNoteSearchQuery.MaxTextLength, _repository.SearchCalls[1].Text!.Length);
    }

    // Sem usuário não há "meu acompanhamento": o filtro é ignorado em vez de esconder tudo
    [Fact]
    public async Task Search_TrackingFilterWithoutUser_IsIgnored()
    {
        await CreateService().SearchTechnicalNotesAsync(new TechnicalNoteSearchQuery { TrackingStatus = TrackingStatus.Implemented });

        NoteSearchCriteria criteria = Assert.Single(_repository.SearchCalls);
        Assert.Null(criteria.TrackingStatus);
        Assert.Null(criteria.UserId);
    }

    // Com usuário, a NT que ele não acompanha conta como "não iniciada"; sem usuário não há status (null)
    [Fact]
    public async Task Search_UntrackedNote_IsNotStartedForAUser_AndNullWithoutUser()
    {
        NoteFixture note = NoteFixture.Create("2026.001");
        NoteVersion version = note.AddVersion("1.00", new DateOnly(2026, 10, 1));
        _repository.SearchResult = new NoteSearchPage([Row(note, version, tracking: null)], 1);

        PagedResult<TechnicalNoteListItemDto> withUser = await CreateService().SearchTechnicalNotesAsync(new TechnicalNoteSearchQuery { UserId = Guid.NewGuid() });
        PagedResult<TechnicalNoteListItemDto> withoutUser = await CreateService().SearchTechnicalNotesAsync(new TechnicalNoteSearchQuery());

        Assert.Equal(TrackingStatus.NotStarted, Assert.Single(withUser.Items).TrackingStatus);
        Assert.Null(Assert.Single(withoutUser.Items).TrackingStatus);
    }

    [Fact]
    public async Task Search_ReturnsPageWithTotal()
    {
        NoteFixture note = NoteFixture.Create("2026.001");
        NoteVersion version = note.AddVersion("1.00", new DateOnly(2026, 10, 1));
        _repository.SearchResult = new NoteSearchPage([Row(note, version)], 45);

        PagedResult<TechnicalNoteListItemDto> result = await CreateService().SearchTechnicalNotesAsync(new TechnicalNoteSearchQuery { Page = 2, PageSize = 20 });

        Assert.Single(result.Items);
        Assert.Equal(45, result.TotalCount);
        Assert.Equal(3, result.TotalPages);
        Assert.True(result.HasMore);
    }

    [Fact]
    public async Task Search_MapsRowWithAnalysisSnippetTrackingAndNextEffectiveMilestone()
    {
        NoteFixture note = NoteFixture.Create("2026.004", NoteFixture.Cte, "Evento novo");
        NoteVersion v1 = note.AddVersion("1.00", new DateOnly(2026, 9, 1));
        NoteVersion v2 = note.AddVersion("1.10", new DateOnly(2026, 10, 1));
        note.AddMilestone(v1, new DateOnly(2026, 10, 25), MilestoneType.Homologation, "Antigo");
        note.AddMilestone(v2, new DateOnly(2026, 10, 21), MilestoneType.Homologation, "Ontem");
        note.AddMilestone(v2, Today, MilestoneType.Production, "Hoje");
        note.AddMilestone(v2, new DateOnly(2026, 12, 1), MilestoneType.Mandatory, "Depois");
        _repository.Sources.Add(note.ToSource());

        string longSummary = string.Join(' ', Enumerable.Repeat("palavra", 80));
        _repository.SearchResult = new NoteSearchPage([Row(note, v2, Content("Novo evento", longSummary), ImpactLevel.Medium, TrackingStatus.Implemented)], 1);

        PagedResult<TechnicalNoteListItemDto> result = await CreateService().SearchTechnicalNotesAsync(new TechnicalNoteSearchQuery());

        TechnicalNoteListItemDto item = Assert.Single(result.Items);
        Assert.Equal(note.Note.Id, item.TechnicalNoteId);
        Assert.Equal("2026.004", item.Number);
        Assert.Equal("Evento novo", item.Title);
        Assert.Equal(NoteFixture.Cte, item.Category);
        Assert.Equal(v2.Id, item.LatestVersionId);
        Assert.Equal("1.10", item.LatestVersion);
        Assert.Equal(AnalysisStatus.Completed, item.AnalysisStatus);
        Assert.Equal(ImpactLevel.Medium, item.Impact);
        Assert.Equal("Novo evento", item.Headline);
        Assert.NotNull(item.Summary);
        Assert.True(item.Summary.Length <= TextSnippet.DefaultMaxLength);
        Assert.EndsWith("…", item.Summary);
        Assert.Equal(TrackingStatus.Implemented, item.TrackingStatus);
        Assert.Equal(2, item.VersionCount);

        // Próximo marco: o de hoje (Brasília), da versão vigente; o de ontem já passou e o da v1.00 foi substituído
        Assert.Equal(new NextMilestoneDto(Today, MilestoneType.Production, "Hoje", 0), item.NextMilestone);

        // Só as NTs da página são carregadas para o cálculo dos marcos
        Assert.Equal([note.Note.Id], Assert.Single(_repository.SourceCalls).NoteIds!);
    }

    [Fact]
    public async Task Search_WithoutAnalysisOrWithUnreadableContent_HasNoHeadline()
    {
        NoteFixture pending = NoteFixture.Create("2026.010");
        NoteVersion pendingVersion = pending.AddVersion("1.00", new DateOnly(2026, 10, 1), AnalysisStatus.Pending);
        NoteFixture broken = NoteFixture.Create("2026.011");
        NoteVersion brokenVersion = broken.AddVersion("1.00", new DateOnly(2026, 10, 1));
        _repository.SearchResult = new NoteSearchPage([Row(pending, pendingVersion), Row(broken, brokenVersion, "{\"headline\":", ImpactLevel.Low)], 2);

        PagedResult<TechnicalNoteListItemDto> result = await CreateService().SearchTechnicalNotesAsync(new TechnicalNoteSearchQuery());

        Assert.All(result.Items, item => Assert.Null(item.Headline));
        Assert.All(result.Items, item => Assert.Null(item.Summary));
        Assert.All(result.Items, item => Assert.Null(item.NextMilestone));
        Assert.Equal(ImpactLevel.Low, result.Items[1].Impact);
    }

    [Fact]
    public async Task Search_EmptyPage_DoesNotLoadMilestones()
    {
        PagedResult<TechnicalNoteListItemDto> result = await CreateService().SearchTechnicalNotesAsync(new TechnicalNoteSearchQuery());

        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalPages);
        Assert.False(result.HasMore);
        Assert.Empty(_repository.SourceCalls);
    }
}
