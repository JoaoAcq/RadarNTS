using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NtRadar.Application.Common;
using NtRadar.Application.Features.Analysis;
using NtRadar.Application.Features.TechnicalNotes;
using NtRadar.Application.Tests.Fakes;
using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;
using NtRadar.Domain.Services;
using AnalysisEntity = NtRadar.Domain.Entities.Analysis;

namespace NtRadar.Application.Tests.Features.Analysis;

// Revisão humana da análise (T-304): promover marco não verificado, concluir a revisão de marcos e
// recolocar na fila uma versão cuja análise falhou
public sealed class AnalysisReviewServiceTests
{
    private const string MissingExcerpt = "Obrigatoriedade a partir de 01/01/2027";
    private static readonly DateTimeOffset Now = new(2026, 10, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly CorrectedDate = new(2027, 1, 4);

    private readonly InMemoryStore _store = new();
    private readonly TechnicalNote _note;

    public AnalysisReviewServiceTests()
    {
        Category nfe = _store.SeedCategory("NFE", "NF-e/NFC-e");
        _note = TechnicalNote.Create("2026.001", "Título da NT", nfe.Id);
        _store.Notes.Add(_note);
    }

    private AnalysisReviewService CreateService() => new(_store, _store, _store, _store);

    private NoteVersion SeedVersion(string version = "1.00", DateOnly? publishedOn = null)
    {
        Uri url = new($"https://example.com/nt-2026-001-{version}.pdf");
        NoteVersion noteVersion = NoteVersion.Create(_note.Id, version, publishedOn ?? new DateOnly(2026, 10, 1), url, FakePdfDownloader.DefaultHash(url));
        _store.Versions.Add(noteVersion);
        return noteVersion;
    }

    // Versão concluída em revisão (nenhum marco verificado) com dois marcos não verificados gravados na análise
    private (NoteVersion Version, AnalysisEntity Analysis) SeedVersionUnderReview()
    {
        NoteVersion version = SeedVersion();
        version.StartAnalysis(Now);
        version.CompleteAnalysis(requiresMilestoneReview: true);

        NoteAnalysisContent content = FakeNoteAnalyzer.DefaultContent() with
        {
            Milestones = [],
            UnverifiedMilestones =
            [
                new UnverifiedMilestone(new DateOnly(2027, 1, 1), MilestoneType.Mandatory, "Obrigatoriedade", MissingExcerpt, AnalysisService.ExcerptNotFoundReason),
                new UnverifiedMilestone(new DateOnly(2026, 11, 1), MilestoneType.Homologation, "Homologação", "Outro trecho", AnalysisService.ExcerptNotFoundReason),
            ],
        };
        AnalysisEntity analysis = AnalysisEntity.Create(version.Id, FakeNoteAnalyzer.ModelName, NoteAnalysisContentJson.Serialize(content), ImpactLevel.High, Now);
        _store.Analyses.Add(analysis);
        return (version, analysis);
    }

    private static PromoteUnverifiedMilestoneCommand Promote(NoteVersion version, AnalysisEntity analysis, int index = 0, string description = "Obrigatoriedade corrigida")
    {
        return new PromoteUnverifiedMilestoneCommand(version.Id, analysis.Id, index, CorrectedDate, MilestoneType.Mandatory, description);
    }

    // ---------- Promover marco não verificado ----------

    [Fact]
    public async Task PromoteUnverifiedMilestoneAsync_CreatesAManuallyCorrectedMilestoneWithTheAiExcerpt()
    {
        (NoteVersion version, AnalysisEntity analysis) = SeedVersionUnderReview();

        MilestoneDto result = await CreateService().PromoteUnverifiedMilestoneAsync(Promote(version, analysis));

        Milestone milestone = Assert.Single(_store.Milestones);
        Assert.Equal(result.Id, milestone.Id);
        Assert.Equal(version.Id, milestone.NoteVersionId);
        Assert.Equal(CorrectedDate, milestone.Date);
        Assert.Equal(MilestoneType.Mandatory, milestone.Type);
        Assert.Equal("Obrigatoriedade corrigida", milestone.Description);
        Assert.Equal(MissingExcerpt, milestone.SourceExcerpt);
        Assert.Null(milestone.SourcePage);
        Assert.True(milestone.IsManuallyCorrected);
        Assert.True(result.IsManuallyCorrected);
        Assert.Equal(1, _store.SaveCount);
    }

    [Fact]
    public async Task PromoteUnverifiedMilestoneAsync_MarksTheItemAsPromotedInTheStoredContentAndKeepsTheRest()
    {
        (NoteVersion version, AnalysisEntity analysis) = SeedVersionUnderReview();

        MilestoneDto result = await CreateService().PromoteUnverifiedMilestoneAsync(Promote(version, analysis));

        // Nenhuma análise nova: a mesma análise ganha a marcação (o histórico mostra o que a IA disse e o que virou marco)
        AnalysisEntity stored = Assert.Single(_store.Analyses);
        NoteAnalysisContent content = NoteAnalysisContentJson.Deserialize(stored.Content);
        Assert.Equal(2, content.UnverifiedMilestones.Count);
        Assert.Equal(result.Id, content.UnverifiedMilestones[0].PromotedMilestoneId);
        Assert.Equal(new DateOnly(2027, 1, 1), content.UnverifiedMilestones[0].Date);
        Assert.Equal("Obrigatoriedade", content.UnverifiedMilestones[0].Description);
        Assert.Null(content.UnverifiedMilestones[1].PromotedMilestoneId);
        Assert.Equal("Novo leiaute", content.Headline);
    }

    [Fact]
    public async Task PromoteUnverifiedMilestoneAsync_VersionDecidesTheTimelineWithThePromotedMilestone()
    {
        NoteVersion older = SeedVersion("1.00", new DateOnly(2026, 8, 1));
        older.StartAnalysis(Now);
        older.CompleteAnalysis();
        _store.Milestones.Add(Milestone.Create(older.Id, new DateOnly(2026, 8, 20), MilestoneType.Production, "Antigo", "trecho antigo"));
        NoteVersion newer = SeedVersion("1.10", new DateOnly(2026, 10, 1));
        newer.StartAnalysis(Now);
        newer.CompleteAnalysis(requiresMilestoneReview: true);
        AnalysisEntity analysis = AnalysisEntity.Create(
            newer.Id,
            FakeNoteAnalyzer.ModelName,
            NoteAnalysisContentJson.Serialize(FakeNoteAnalyzer.DefaultContent() with
            {
                Milestones = [],
                UnverifiedMilestones = [new UnverifiedMilestone(new DateOnly(2027, 1, 1), MilestoneType.Mandatory, "Obrigatoriedade", MissingExcerpt, AnalysisService.ExcerptNotFoundReason)],
            }),
            ImpactLevel.High,
            Now);
        _store.Analyses.Add(analysis);

        MilestoneDto promoted = await CreateService().PromoteUnverifiedMilestoneAsync(Promote(newer, analysis));

        Milestone effective = Assert.Single(MilestoneTimeline.Effective([older, newer], _store.Milestones));
        Assert.Equal(promoted.Id, effective.Id);
    }

    [Fact]
    public async Task PromoteUnverifiedMilestoneAsync_AlreadyPromoted_ThrowsConflictAndSavesNothing()
    {
        (NoteVersion version, AnalysisEntity analysis) = SeedVersionUnderReview();
        AnalysisReviewService service = CreateService();
        await service.PromoteUnverifiedMilestoneAsync(Promote(version, analysis));
        string contentAfterFirst = analysis.Content;

        await Assert.ThrowsAsync<ConflictException>(() => service.PromoteUnverifiedMilestoneAsync(Promote(version, analysis)));

        Assert.Single(_store.Milestones);
        Assert.Equal(contentAfterFirst, analysis.Content);
        Assert.Equal(1, _store.SaveCount);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public async Task PromoteUnverifiedMilestoneAsync_IndexOutOfRange_ThrowsNotFound(int index)
    {
        (NoteVersion version, AnalysisEntity analysis) = SeedVersionUnderReview();

        await Assert.ThrowsAsync<NotFoundException>(() => CreateService().PromoteUnverifiedMilestoneAsync(Promote(version, analysis, index)));

        Assert.Empty(_store.Milestones);
        Assert.Equal(0, _store.SaveCount);
    }

    [Fact]
    public async Task PromoteUnverifiedMilestoneAsync_UnknownVersion_ThrowsNotFound()
    {
        (_, AnalysisEntity analysis) = SeedVersionUnderReview();

        await Assert.ThrowsAsync<NotFoundException>(() => CreateService().PromoteUnverifiedMilestoneAsync(
            new PromoteUnverifiedMilestoneCommand(Guid.NewGuid(), analysis.Id, 0, CorrectedDate, MilestoneType.Mandatory, "Marco")));
    }

    [Fact]
    public async Task PromoteUnverifiedMilestoneAsync_VersionWithoutAnalysis_ThrowsNotFound()
    {
        NoteVersion version = SeedVersion();

        await Assert.ThrowsAsync<NotFoundException>(() => CreateService().PromoteUnverifiedMilestoneAsync(
            new PromoteUnverifiedMilestoneCommand(version.Id, Guid.NewGuid(), 0, CorrectedDate, MilestoneType.Mandatory, "Marco")));
    }

    // A tela mostrou uma análise que já não é a vigente (reanálise no meio): o índice pode apontar para outro marco
    [Fact]
    public async Task PromoteUnverifiedMilestoneAsync_AnalysisIsNotTheLatest_ThrowsConflict()
    {
        (NoteVersion version, AnalysisEntity old) = SeedVersionUnderReview();
        AnalysisEntity latest = AnalysisEntity.Create(version.Id, FakeNoteAnalyzer.ModelName, old.Content, ImpactLevel.High, Now.AddHours(1));
        _store.Analyses.Add(latest);

        await Assert.ThrowsAsync<ConflictException>(() => CreateService().PromoteUnverifiedMilestoneAsync(Promote(version, old)));

        Assert.Empty(_store.Milestones);
        Assert.Equal(0, _store.SaveCount);
    }

    [Fact]
    public async Task PromoteUnverifiedMilestoneAsync_BlankDescription_ThrowsDomainExceptionAndKeepsTheContent()
    {
        (NoteVersion version, AnalysisEntity analysis) = SeedVersionUnderReview();
        string original = analysis.Content;

        await Assert.ThrowsAsync<DomainException>(() => CreateService().PromoteUnverifiedMilestoneAsync(Promote(version, analysis, description: " ")));

        Assert.Empty(_store.Milestones);
        Assert.Equal(original, analysis.Content);
        Assert.Equal(0, _store.SaveCount);
    }

    [Fact]
    public async Task PromoteUnverifiedMilestoneAsync_SaveFailure_LeavesNothingPromoted()
    {
        (NoteVersion version, AnalysisEntity analysis) = SeedVersionUnderReview();
        string original = analysis.Content;
        _store.SaveFailures.Enqueue(new InvalidOperationException("banco fora do ar"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().PromoteUnverifiedMilestoneAsync(Promote(version, analysis)));

        Assert.Empty(_store.Milestones);
        Assert.Equal(original, analysis.Content);
    }

    // T-305: duas promoções simultâneas leem a mesma análise; a segunda gravação é recusada pelo token de concorrência
    // (xmin da análise) e o IUnitOfWork a traduz para ConflictException de alteração concorrente
    [Fact]
    public async Task PromoteUnverifiedMilestoneAsync_ConcurrentPromotion_ThrowsConcurrentChangeConflictAndLeavesNothingPromoted()
    {
        (NoteVersion version, AnalysisEntity analysis) = SeedVersionUnderReview();
        string original = analysis.Content;
        _store.SaveFailures.Enqueue(new ConflictException(ConflictMessages.ConcurrentChange, ConflictReason.ConcurrentChange));

        ConflictException conflict = await Assert.ThrowsAsync<ConflictException>(() => CreateService().PromoteUnverifiedMilestoneAsync(Promote(version, analysis)));

        Assert.Equal(ConflictReason.ConcurrentChange, conflict.Reason);
        Assert.Equal(ConflictMessages.ConcurrentChange, conflict.Message);
        Assert.Empty(_store.Milestones);
        Assert.Equal(original, analysis.Content);
    }

    // Conflitos detectados pelo próprio caso de uso: dado desatualizado na tela, não alteração concorrente na gravação
    [Fact]
    public async Task PromoteUnverifiedMilestoneAsync_AlreadyPromoted_ConflictReasonIsOutdated()
    {
        (NoteVersion version, AnalysisEntity analysis) = SeedVersionUnderReview();
        AnalysisReviewService service = CreateService();
        await service.PromoteUnverifiedMilestoneAsync(Promote(version, analysis));

        ConflictException conflict = await Assert.ThrowsAsync<ConflictException>(() => service.PromoteUnverifiedMilestoneAsync(Promote(version, analysis)));

        Assert.Equal(ConflictReason.Outdated, conflict.Reason);
    }

    // O marco promovido é humano: a reanálise da versão não o apaga, e a nova análise começa sem promoções
    [Fact]
    public async Task PromoteUnverifiedMilestoneAsync_PromotedMilestoneSurvivesAReanalysis()
    {
        NoteVersion version = SeedVersion();
        FakeNoteAnalyzer analyzer = new();
        analyzer.Returns("2026.001", FakeNoteAnalyzer.DefaultContent(
            new AnalyzedMilestone(new DateOnly(2027, 1, 1), MilestoneType.Mandatory, "Obrigatoriedade", MissingExcerpt)));
        AnalysisService analysisService = new(
            _store, _store, _store, _store, new FakePdfDownloader(), new FakePdfTextExtractor(), analyzer, new FakeTimeProvider(Now), NullLogger<AnalysisService>.Instance);
        AnalysisRunOptions options = new(MaxVersions: 5, StuckAfter: TimeSpan.FromMinutes(30));
        await analysisService.AnalyzePendingAsync(options);
        Assert.True(version.RequiresMilestoneReview);

        MilestoneDto promoted = await CreateService().PromoteUnverifiedMilestoneAsync(Promote(version, Assert.Single(_store.Analyses)));
        version.MarkForReanalysis();
        await analysisService.AnalyzePendingAsync(options);

        Assert.Equal(promoted.Id, Assert.Single(_store.Milestones).Id);
        Assert.Equal(2, _store.Analyses.Count);
        NoteAnalysisContent latest = NoteAnalysisContentJson.Deserialize(_store.Analyses[1].Content);
        Assert.Null(Assert.Single(latest.UnverifiedMilestones).PromotedMilestoneId);
    }

    // ---------- Concluir a revisão de marcos ----------

    [Fact]
    public async Task ConcludeMilestoneReviewAsync_ClearsTheFlagAndSaves()
    {
        (NoteVersion version, _) = SeedVersionUnderReview();

        await CreateService().ConcludeMilestoneReviewAsync(version.Id);

        Assert.False(version.RequiresMilestoneReview);
        Assert.Equal(1, _store.SaveCount);
    }

    [Fact]
    public async Task ConcludeMilestoneReviewAsync_UnknownVersion_ThrowsNotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => CreateService().ConcludeMilestoneReviewAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task ConcludeMilestoneReviewAsync_NotUnderReview_ThrowsDomainException()
    {
        NoteVersion version = SeedVersion();

        await Assert.ThrowsAsync<DomainException>(() => CreateService().ConcludeMilestoneReviewAsync(version.Id));

        Assert.Equal(0, _store.SaveCount);
    }

    // ---------- Recolocar na fila uma versão Failed ----------

    [Fact]
    public async Task RequeueFailedAnalysisAsync_FailedVersion_ReturnsToPendingWithAttemptsReset()
    {
        NoteVersion version = SeedVersion();
        version.StartAnalysis(Now);
        version.FailAnalysis();

        await CreateService().RequeueFailedAnalysisAsync(version.Id);

        Assert.Equal(AnalysisStatus.Pending, version.AnalysisStatus);
        Assert.Equal(0, version.AnalysisAttempts);
        Assert.True(version.NeedsReanalysis);
        Assert.Equal(1, _store.SaveCount);
    }

    [Fact]
    public async Task RequeueFailedAnalysisAsync_UnknownVersion_ThrowsNotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => CreateService().RequeueFailedAnalysisAsync(Guid.NewGuid()));
    }

    [Theory]
    [InlineData(AnalysisStatus.Pending)]
    [InlineData(AnalysisStatus.InProgress)]
    [InlineData(AnalysisStatus.Completed)]
    public async Task RequeueFailedAnalysisAsync_VersionNotFailed_ThrowsDomainException(AnalysisStatus status)
    {
        NoteVersion version = SeedVersion();
        if (status != AnalysisStatus.Pending)
        {
            version.StartAnalysis(Now);
        }

        if (status == AnalysisStatus.Completed)
        {
            version.CompleteAnalysis();
        }

        await Assert.ThrowsAsync<DomainException>(() => CreateService().RequeueFailedAnalysisAsync(version.Id));

        Assert.Equal(status, version.AnalysisStatus);
        Assert.Equal(0, _store.SaveCount);
    }
}
