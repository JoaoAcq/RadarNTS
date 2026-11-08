using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;
using NtRadar.Infrastructure.Persistence;
using NtRadar.Infrastructure.Persistence.Repositories;

namespace NtRadar.Infrastructure.Tests.Persistence.Repositories;

// Lado de leitura das telas (T-407) sobre o provedor InMemory do EF Core.
// Limites do InMemory: compara strings em C# (ordinal), não aplica citext nem collation do PostgreSQL e não traduz SQL.
// Por isso a busca usa lower() explícito (igual nos dois provedores) e um teste à parte confere que as consultas
// são traduzíveis para o PostgreSQL (ToQueryString com o Npgsql, sem conectar). A busca não ignora acentos
// (precisaria da extensão unaccent), só maiúsculas/minúsculas
public sealed class NoteReadRepositoryTests : IDisposable
{
    private static readonly DateTimeOffset Moment = new(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly DbContextOptions<NtRadarDbContext> _options;
    private readonly NtRadarDbContext _context;

    public NoteReadRepositoryTests()
    {
        _options = new DbContextOptionsBuilder<NtRadarDbContext>()
            .UseInMemoryDatabase($"ntradar-read-{Guid.NewGuid()}")
            .Options;

        _context = new NtRadarDbContext(_options);
        _context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    // Repositório sobre outro contexto: as leituras vêm do "banco", não do que o contexto de semeadura rastreia
    private NoteReadRepository NewRepository() => new(new NtRadarDbContext(_options));

    private Guid CategoryId(string code) => _context.Categories.Single(category => category.Code == code).Id;

    private TechnicalNote AddNote(string number, string title, string categoryCode = "NFE")
    {
        TechnicalNote note = TechnicalNote.Create(number, title, CategoryId(categoryCode));
        _context.Add(note);
        return note;
    }

    private NoteVersion AddVersion(TechnicalNote note, string? version, DateOnly publishedOn, AnalysisStatus status = AnalysisStatus.Completed, bool review = false)
    {
        NoteVersion noteVersion = NoteVersion.Create(note.Id, version, publishedOn, new Uri($"https://example.com/{note.Number}-{version}.pdf"), null);
        if (status is AnalysisStatus.Completed or AnalysisStatus.Failed)
        {
            noteVersion.StartAnalysis(Moment);
            if (status == AnalysisStatus.Completed)
            {
                noteVersion.CompleteAnalysis(review);
            }
            else
            {
                noteVersion.FailAnalysis();
            }
        }

        _context.Add(noteVersion);
        return noteVersion;
    }

    private Analysis AddAnalysis(NoteVersion version, ImpactLevel impact, DateTimeOffset generatedAt, string content = "{\"headline\":\"x\"}")
    {
        Analysis analysis = Analysis.Create(version.Id, "modelo-teste", content, impact, generatedAt);
        _context.Add(analysis);
        return analysis;
    }

    private static NoteSearchCriteria Criteria(
        string? text = null,
        IReadOnlyList<string>? categories = null,
        ImpactLevel? impact = null,
        AnalysisStatus? status = null,
        TrackingStatus? tracking = null,
        Guid? userId = null,
        TechnicalNoteOrder order = TechnicalNoteOrder.Recent,
        int skip = 0,
        int take = 20)
    {
        return new NoteSearchCriteria(text, categories ?? [], impact, status, tracking, userId, order, skip, take);
    }

    // NF-e 2026.001 (v1.00 e v1.10, análises High e depois Low na v1.10), NF-e 2025.010 (Failed),
    // CT-e 2026.002 (Pending, título com acento) e MDF-e 2026.003 sem versão
    private (TechnicalNote Layout, TechnicalNote Failed, TechnicalNote Cte, NoteVersion LayoutLatest) SeedCatalog()
    {
        TechnicalNote layout = AddNote("2026.001", "Leiaute da NF-e: novos campos");
        AddVersion(layout, "1.00", new DateOnly(2026, 9, 1));
        NoteVersion layoutLatest = AddVersion(layout, "1.10", new DateOnly(2026, 10, 1));
        AddAnalysis(layoutLatest, ImpactLevel.High, Moment);
        AddAnalysis(layoutLatest, ImpactLevel.Low, Moment.AddDays(1), "{\"headline\":\"vigente\"}");

        TechnicalNote failed = AddNote("2025.010", "Responsável técnico");
        AddVersion(failed, "1.00", new DateOnly(2026, 8, 1), AnalysisStatus.Failed);

        TechnicalNote cte = AddNote("2026.002", "Evento de Insucesso na entrega", "CTE");
        AddVersion(cte, "1.00", new DateOnly(2026, 10, 5), AnalysisStatus.Pending);

        AddNote("2026.003", "Sem versão", "MDFE");

        _context.SaveChanges();
        return (layout, failed, cte, layoutLatest);
    }

    [Fact]
    public async Task Count_ReturnsNotesCompletedVersionsAndCategories()
    {
        SeedCatalog();

        NoteCounts counts = await NewRepository().CountAsync();

        Assert.Equal(new NoteCounts(MonitoredNotes: 4, CompletedAnalyses: 2, CategoriesCovered: 3, TotalCategories: 4), counts);
    }

    [Fact]
    public async Task Search_ReturnsEachNoteWithItsLatestVersion_AndSkipsNotesWithoutVersions()
    {
        (TechnicalNote layout, _, _, NoteVersion layoutLatest) = SeedCatalog();

        NoteSearchPage page = await NewRepository().SearchAsync(Criteria());

        Assert.Equal(3, page.TotalCount);
        NoteListRow row = page.Rows.Single(r => r.TechnicalNoteId == layout.Id);
        Assert.Equal(layoutLatest.Id, row.LatestVersionId);
        Assert.Equal("1.10", row.LatestVersion);
        Assert.Equal(new DateOnly(2026, 10, 1), row.PublishedOn);
        Assert.Equal("NFE", row.CategoryCode);
        Assert.Equal("NF-e/NFC-e", row.CategoryName);
        Assert.Equal(AnalysisStatus.Completed, row.AnalysisStatus);
        Assert.Equal(2, row.VersionCount);

        // Análise vigente (maior GeneratedAt) da versão mais recente
        Assert.Equal(ImpactLevel.Low, row.Impact);
        Assert.Equal("{\"headline\":\"vigente\"}", row.AnalysisContent);
        Assert.Null(row.TrackingStatus);
    }

    [Fact]
    public async Task Search_OrdersByMostRecentPublication_OrByNumber()
    {
        SeedCatalog();

        NoteSearchPage recent = await NewRepository().SearchAsync(Criteria());
        NoteSearchPage byNumber = await NewRepository().SearchAsync(Criteria(order: TechnicalNoteOrder.Number));

        Assert.Equal(["2026.002", "2026.001", "2025.010"], recent.Rows.Select(row => row.Number));
        Assert.Equal(["2025.010", "2026.001", "2026.002"], byNumber.Rows.Select(row => row.Number));
    }

    [Fact]
    public async Task Search_PaginatesAndKeepsTheFilteredTotal()
    {
        SeedCatalog();

        NoteSearchPage page = await NewRepository().SearchAsync(Criteria(order: TechnicalNoteOrder.Number, skip: 1, take: 1));

        Assert.Equal(3, page.TotalCount);
        Assert.Equal("2026.001", Assert.Single(page.Rows).Number);
    }

    // O texto chega em minúsculas da Application; número e título são comparados com lower()
    [Theory]
    [InlineData("leiaute", "2026.001")]
    [InlineData("2025.0", "2025.010")]
    [InlineData("insucesso", "2026.002")]
    [InlineData("responsável", "2025.010")]
    public async Task Search_MatchesNumberOrTitle_IgnoringCase(string text, string expectedNumber)
    {
        SeedCatalog();

        NoteSearchPage page = await NewRepository().SearchAsync(Criteria(text: text));

        Assert.Equal(expectedNumber, Assert.Single(page.Rows).Number);
        Assert.Equal(1, page.TotalCount);
    }

    // Limite documentado: sem unaccent, "responsavel" não acha "Responsável"
    [Fact]
    public async Task Search_DoesNotIgnoreAccents()
    {
        SeedCatalog();

        NoteSearchPage page = await NewRepository().SearchAsync(Criteria(text: "responsavel"));

        Assert.Empty(page.Rows);
    }

    [Fact]
    public async Task Search_FiltersByCategoryImpactAndAnalysisStatusOfTheLatestVersion()
    {
        SeedCatalog();
        NoteReadRepository repository = NewRepository();

        Assert.Equal(["2026.002"], (await repository.SearchAsync(Criteria(categories: ["CTE"]))).Rows.Select(row => row.Number));
        Assert.Equal(2, (await repository.SearchAsync(Criteria(categories: ["NFE", "MDFE"]))).TotalCount);

        // A v1.10 teve uma análise High substituída por uma Low: só a vigente conta
        Assert.Equal(["2026.001"], (await repository.SearchAsync(Criteria(impact: ImpactLevel.Low))).Rows.Select(row => row.Number));
        Assert.Empty((await repository.SearchAsync(Criteria(impact: ImpactLevel.High))).Rows);

        Assert.Equal(["2025.010"], (await repository.SearchAsync(Criteria(status: AnalysisStatus.Failed))).Rows.Select(row => row.Number));
        Assert.Equal(["2026.002"], (await repository.SearchAsync(Criteria(status: AnalysisStatus.Pending))).Rows.Select(row => row.Number));
    }

    // Sem acompanhamento a NT conta como NotStarted para o filtro, mas a linha traz o status só de quem acompanha
    [Fact]
    public async Task Search_FiltersByTrackingStatusOfTheUser()
    {
        (TechnicalNote layout, TechnicalNote failed, _, _) = SeedCatalog();
        Guid userId = Guid.NewGuid();
        Tracking tracking = Tracking.Create(userId, layout.Id);
        tracking.ChangeStatus(TrackingStatus.Implemented);
        Tracking otherUser = Tracking.Create(Guid.NewGuid(), failed.Id);
        otherUser.ChangeStatus(TrackingStatus.Implemented);
        _context.AddRange(tracking, otherUser);
        _context.SaveChanges();
        NoteReadRepository repository = NewRepository();

        NoteSearchPage implemented = await repository.SearchAsync(Criteria(tracking: TrackingStatus.Implemented, userId: userId));
        NoteSearchPage notStarted = await repository.SearchAsync(Criteria(tracking: TrackingStatus.NotStarted, userId: userId));
        NoteSearchPage withUser = await repository.SearchAsync(Criteria(userId: userId));

        NoteListRow row = Assert.Single(implemented.Rows);
        Assert.Equal(layout.Id, row.TechnicalNoteId);
        Assert.Equal(TrackingStatus.Implemented, row.TrackingStatus);
        Assert.Equal(["2026.002", "2025.010"], notStarted.Rows.Select(r => r.Number));
        Assert.Equal([null, TrackingStatus.Implemented, null], withUser.Rows.Select(r => r.TrackingStatus));
    }

    [Fact]
    public async Task ListMilestoneSources_ReturnsAllVersionsAndMilestones_FilteredByCategoryOrNote()
    {
        (TechnicalNote layout, _, TechnicalNote cte, NoteVersion layoutLatest) = SeedCatalog();
        Milestone milestone = Milestone.Create(layoutLatest.Id, new DateOnly(2026, 11, 1), MilestoneType.Homologation, "Homologação", "trecho", 2);
        _context.Add(milestone);
        _context.SaveChanges();
        NoteReadRepository repository = NewRepository();

        IReadOnlyList<NoteMilestoneSource> all = await repository.ListMilestoneSourcesAsync(null, null);
        IReadOnlyList<NoteMilestoneSource> cteOnly = await repository.ListMilestoneSourcesAsync(["CTE"], null);
        IReadOnlyList<NoteMilestoneSource> byNote = await repository.ListMilestoneSourcesAsync(null, [layout.Id]);

        Assert.Equal(4, all.Count);
        NoteMilestoneSource layoutSource = Assert.Single(byNote);
        Assert.Equal(2, layoutSource.Versions.Count);
        Assert.Equal(milestone.Id, Assert.Single(layoutSource.Milestones).Id);
        Assert.Equal("NFE", layoutSource.Category.Code);
        Assert.Equal("Leiaute da NF-e: novos campos", layoutSource.Title);
        Assert.Equal(cte.Id, Assert.Single(cteOnly).TechnicalNoteId);
        Assert.Empty(all.Single(source => source.Number == "2026.003").Versions);
    }

    // Empate de data: a versão nula é a mais antiga (igual ao MilestoneTimeline); no PostgreSQL o DESC poria o NULL primeiro
    [Fact]
    public async Task Search_OnPublishedOnTie_NullVersionIsTheOldest()
    {
        TechnicalNote note = AddNote("2026.010", "Empate de data");
        AddVersion(note, null, new DateOnly(2026, 10, 1));
        NoteVersion numbered = AddVersion(note, "1.00", new DateOnly(2026, 10, 1));
        _context.SaveChanges();

        NoteSearchPage page = await NewRepository().SearchAsync(Criteria());

        Assert.Equal(numbered.Id, Assert.Single(page.Rows).LatestVersionId);
    }

    // Marco de uma versão que não está entre as carregadas (inserido entre as duas consultas) é ignorado
    [Fact]
    public void MilestonesOfVersions_IgnoresMilestonesOfVersionsNotLoaded()
    {
        TechnicalNote note = AddNote("2026.011", "Concorrência");
        NoteVersion loaded = AddVersion(note, "1.00", new DateOnly(2026, 10, 1));
        Milestone kept = Milestone.Create(loaded.Id, new DateOnly(2026, 11, 1), MilestoneType.Production, "Produção", null);
        Milestone orphan = Milestone.Create(Guid.NewGuid(), new DateOnly(2026, 11, 2), MilestoneType.Mandatory, "Obrigatoriedade", null);

        List<Milestone> result = NoteReadRepository.MilestonesOfVersions([loaded], [kept, orphan]);

        Assert.Equal(kept.Id, Assert.Single(result).Id);
    }

    [Fact]
    public async Task GetDetail_ReturnsNoteCategoryVersionsAndMilestones_OrNull()
    {
        (TechnicalNote layout, _, _, NoteVersion layoutLatest) = SeedCatalog();
        _context.Add(Milestone.Create(layoutLatest.Id, new DateOnly(2026, 11, 1), MilestoneType.Production, "Produção", null));
        _context.SaveChanges();
        NoteReadRepository repository = NewRepository();

        NoteDetailData? detail = await repository.GetDetailAsync(layout.Id);

        Assert.NotNull(detail);
        Assert.Equal("2026.001", detail.Note.Number);
        Assert.Equal("NFE", detail.Category.Code);
        Assert.Equal(2, detail.Versions.Count);
        Assert.Single(detail.Milestones);
        Assert.Null(await repository.GetDetailAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetLatestAnalysis_ReturnsTheNewestAnalysisOfTheVersion_Untracked()
    {
        (_, _, _, NoteVersion layoutLatest) = SeedCatalog();
        await using NtRadarDbContext context = new(_options);
        NoteReadRepository repository = new(context);

        Analysis? analysis = await repository.GetLatestAnalysisAsync(layoutLatest.Id);

        Assert.NotNull(analysis);
        Assert.Equal(ImpactLevel.Low, analysis.Impact);
        Assert.Equal(EntityState.Detached, context.Entry(analysis).State);
        Assert.Null(await repository.GetLatestAnalysisAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetTracking_ReturnsTrackingAndAnnotationsNewestFirst_OrNull()
    {
        (TechnicalNote layout, _, _, _) = SeedCatalog();
        Guid userId = Guid.NewGuid();
        Tracking tracking = Tracking.Create(userId, layout.Id);
        _context.AddRange(
            tracking,
            Annotation.Create(tracking.Id, "Primeira", Moment),
            Annotation.Create(tracking.Id, "Segunda", Moment.AddDays(1)));
        _context.SaveChanges();
        NoteReadRepository repository = NewRepository();

        TrackingData? data = await repository.GetTrackingAsync(userId, layout.Id);

        Assert.NotNull(data);
        Assert.Equal(tracking.Id, data.Tracking.Id);
        Assert.Equal(["Segunda", "Primeira"], data.Annotations.Select(annotation => annotation.Text));
        Assert.Null(await repository.GetTrackingAsync(Guid.NewGuid(), layout.Id));
    }

    [Fact]
    public async Task ListPreferredCategoryCodes_ReturnsTheCodesOfTheUser()
    {
        Guid userId = Guid.NewGuid();
        _context.AddRange(
            UserCategory.Create(userId, CategoryId("CTE")),
            UserCategory.Create(userId, CategoryId("NFE")),
            UserCategory.Create(Guid.NewGuid(), CategoryId("MDFE")));
        _context.SaveChanges();

        IReadOnlyList<string> codes = await NewRepository().ListPreferredCategoryCodesAsync(userId);

        Assert.Equal(["CTE", "NFE"], codes);
        Assert.Empty(await NewRepository().ListPreferredCategoryCodesAsync(Guid.NewGuid()));
    }
}
