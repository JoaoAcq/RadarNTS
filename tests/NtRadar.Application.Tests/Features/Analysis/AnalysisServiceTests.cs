using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NtRadar.Application.Common;
using NtRadar.Application.Features.Analysis;
using NtRadar.Application.Tests.Fakes;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;
using NtRadar.Domain.Services;

namespace NtRadar.Application.Tests.Features.Analysis;

// Caso de uso da análise (T-303): versões pendentes -> PDF -> texto -> IA -> marcos verificados no PDF -> JSONB + marcos
public sealed class AnalysisServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly AnalysisRunOptions Options = new(MaxVersions: 5, StuckAfter: TimeSpan.FromMinutes(30));

    private readonly InMemoryStore _store = new();
    private readonly FakePdfDownloader _downloader = new();
    private readonly FakePdfTextExtractor _extractor = new();
    private readonly FakeNoteAnalyzer _analyzer = new();
    private readonly FakeTimeProvider _time = new(Now);
    private readonly Category _nfe;

    public AnalysisServiceTests()
    {
        _nfe = _store.SeedCategory("NFE", "NF-e/NFC-e");
    }

    private AnalysisService CreateService()
    {
        return new AnalysisService(_store, _store, _store, _store, _downloader, _extractor, _analyzer, _time, NullLogger<AnalysisService>.Instance);
    }

    // Semeia uma NT gravada com uma versão pendente (PDF com URL própria por número)
    private NoteVersion SeedVersion(string number = "2026.001", string? version = "1.00", DateOnly? publishedOn = null)
    {
        TechnicalNote note = _store.Notes.SingleOrDefault(n => n.Number == number)
            ?? TechnicalNote.Create(number, "Título da NT " + number, _nfe.Id);
        if (!_store.Notes.Contains(note))
        {
            _store.Notes.Add(note);
        }

        Uri url = PdfUrl(number, version);
        NoteVersion noteVersion = NoteVersion.Create(note.Id, version, publishedOn ?? new DateOnly(2026, 10, 1), url, FakePdfDownloader.DefaultHash(url));
        _store.Versions.Add(noteVersion);
        return noteVersion;
    }

    private static Uri PdfUrl(string number, string? version) => new($"https://example.com/nt-{number}-{version ?? "sv"}.pdf");

    private static NoteAnalysisContent Content(params AnalyzedMilestone[] milestones) => FakeNoteAnalyzer.DefaultContent(milestones);

    private static AnalyzedMilestone AiMilestone(MilestoneType type, string excerpt, int day = 1, string description = "Marco")
    {
        return new AnalyzedMilestone(new DateOnly(2026, 9, day), type, description, excerpt);
    }

    // ---------- Sucesso ----------

    // F-002: NT conjunta publicada em dois portais com o mesmo PDF é analisada uma vez só
    [Fact]
    public async Task AnalyzePendingAsync_SamePdfInAnotherCategory_ReusesTheAnalysisWithoutCallingTheAi()
    {
        NoteVersion nfe = SeedVersion(number: "NTC 2025.001", version: null);
        Category cte = _store.SeedCategory("CTE", "CT-e");
        TechnicalNote cteNote = TechnicalNote.Create("NTC 2025.001", "NT conjunta", cte.Id);
        _store.Notes.Add(cteNote);
        NoteVersion cteVersion = NoteVersion.Create(
            cteNote.Id, null, new DateOnly(2026, 9, 30), new Uri("https://example.com/cte-conjunta.pdf"), nfe.PdfSha256!);
        _store.Versions.Add(cteVersion);

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        Assert.Single(_analyzer.Requests);
        Assert.Equal(2, summary.Completed);
        Assert.Equal(AnalysisStatus.Completed, cteVersion.AnalysisStatus);
        Assert.Equal(_store.Analyses[0].Content, Assert.Single(_store.Analyses, a => a.NoteVersionId == cteVersion.Id).Content);

        List<Milestone> copied = [.. _store.Milestones.Where(m => m.NoteVersionId == cteVersion.Id)];
        Assert.Equal(2, copied.Count);
        Assert.All(copied, milestone => Assert.NotNull(milestone.SourceExcerpt));
        Assert.Equal(1, copied.Single(m => m.Type == MilestoneType.Homologation).SourcePage);
    }

    [Fact]
    public async Task AnalyzePendingAsync_Success_StoresAnalysisAndVerifiedMilestones()
    {
        NoteVersion version = SeedVersion();

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        Assert.Equal(AnalysisStatus.Completed, version.AnalysisStatus);
        Assert.False(version.NeedsReanalysis);

        Domain.Entities.Analysis analysis = Assert.Single(_store.Analyses);
        Assert.Equal(version.Id, analysis.NoteVersionId);
        Assert.Equal(FakeNoteAnalyzer.ModelName, analysis.AiModel);
        Assert.Equal(ImpactLevel.High, analysis.Impact);
        Assert.Equal(Now, analysis.GeneratedAt);

        Assert.Equal(2, _store.Milestones.Count);
        Assert.All(_store.Milestones, milestone => Assert.Equal(version.Id, milestone.NoteVersionId));
        Milestone homologation = Assert.Single(_store.Milestones, m => m.Type == MilestoneType.Homologation);
        Assert.Equal(new DateOnly(2026, 9, 1), homologation.Date);
        Assert.Equal(FakeNoteAnalyzer.HomologationExcerpt, homologation.SourceExcerpt);
        Assert.False(homologation.IsManuallyCorrected);

        // Página onde o trecho foi achado (FindPageNumber)
        Assert.Equal(1, homologation.SourcePage);
        Assert.Equal(2, _store.Milestones.Single(m => m.Type == MilestoneType.Production).SourcePage);
        Assert.False(version.RequiresMilestoneReview);

        Assert.Equal(1, summary.Completed);
        Assert.Equal(2, summary.MilestonesCreated);
        Assert.Equal(0, summary.MilestonesUnverified);
        Assert.Equal(AnalysisRunStopReason.None, summary.StopReason);
    }

    [Fact]
    public async Task AnalyzePendingAsync_SendsTheNoteIdentificationAndPdfText()
    {
        SeedVersion(number: "2026.001", version: "1.10");

        await CreateService().AnalyzePendingAsync(Options);

        NoteAnalysisRequest request = Assert.Single(_analyzer.Requests);
        Assert.Equal("2026.001", request.NoteNumber);
        Assert.Equal("1.10", request.Version);
        Assert.Equal("NFE", request.CategoryCode);
        Assert.Equal("Título da NT 2026.001", request.Title);
        Assert.Same(FakePdfTextExtractor.DefaultText, request.Text);
        Assert.Equal([PdfUrl("2026.001", "1.10")], _downloader.Downloads);
    }

    [Fact]
    public async Task AnalyzePendingAsync_VersionWithoutNumber_SendsAPlaceholderVersion()
    {
        SeedVersion(version: null);

        await CreateService().AnalyzePendingAsync(Options);

        Assert.Equal(AnalysisService.NoVersionLabel, Assert.Single(_analyzer.Requests).Version);
    }

    [Fact]
    public async Task AnalyzePendingAsync_StoresTheValidatedContentAsJsonNotTheRawResponse()
    {
        SeedVersion();

        await CreateService().AnalyzePendingAsync(Options);

        string json = Assert.Single(_store.Analyses).Content;
        Assert.DoesNotContain("raw", json, StringComparison.Ordinal);

        NoteAnalysisContent stored = NoteAnalysisContentJson.Deserialize(json);
        Assert.Equal("Novo leiaute", stored.Headline);
        Assert.Equal(ImpactLevel.High, stored.Impact);
        Assert.Equal(2, stored.Milestones.Count);
        Assert.Equal("vTotTrib", Assert.Single(stored.DeveloperAnalysis.Changes).Element);
        Assert.Equal(new Uri("https://example.com/manual.pdf"), Assert.Single(stored.Documentation).Url);
    }

    // ---------- Verificação do trecho de origem ----------

    [Fact]
    public async Task AnalyzePendingAsync_MilestoneWhoseExcerptIsNotInThePdf_IsKeptOnlyAsUnverifiedInTheContent()
    {
        NoteVersion version = SeedVersion();
        _analyzer.Returns("2026.001", Content(
            AiMilestone(MilestoneType.Homologation, FakeNoteAnalyzer.HomologationExcerpt),
            AiMilestone(MilestoneType.Mandatory, "Obrigatoriedade a partir de 01/01/2027", description: "Inventado")));

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        // Nenhum Milestone é criado para o marco não verificado...
        Milestone kept = Assert.Single(_store.Milestones);
        Assert.Equal(MilestoneType.Homologation, kept.Type);

        // ...mas ele não some: fica no conteúdo gravado, em unverifiedMilestones, com o motivo
        NoteAnalysisContent stored = NoteAnalysisContentJson.Deserialize(Assert.Single(_store.Analyses).Content);
        Assert.Equal(MilestoneType.Homologation, Assert.Single(stored.Milestones).Type);
        UnverifiedMilestone unverified = Assert.Single(stored.UnverifiedMilestones);
        Assert.Equal(new DateOnly(2026, 9, 1), unverified.Date);
        Assert.Equal(MilestoneType.Mandatory, unverified.Type);
        Assert.Equal("Inventado", unverified.Description);
        Assert.Equal("Obrigatoriedade a partir de 01/01/2027", unverified.SourceExcerpt);
        Assert.Equal(AnalysisService.ExcerptNotFoundReason, unverified.Reason);

        using JsonDocument document = JsonDocument.Parse(_store.Analyses[0].Content);
        Assert.Equal(1, document.RootElement.GetProperty("unverifiedMilestones").GetArrayLength());

        Assert.False(version.RequiresMilestoneReview);
        Assert.Equal(1, summary.MilestonesUnverified);
        Assert.Equal(1, summary.MilestonesCreated);
        Assert.Equal(1, summary.Completed);
    }

    // Review da T-303: a IA devolveu marcos e nenhum foi verificado
    [Fact]
    public async Task AnalyzePendingAsync_AllMilestonesUnverified_RequiresReviewAndKeepsPreviousVersionsInTheTimeline()
    {
        NoteVersion older = SeedVersion(number: "2026.001", version: "1.00", publishedOn: new DateOnly(2026, 8, 1));
        older.StartAnalysis(Now);
        older.CompleteAnalysis();
        Milestone olderMilestone = Milestone.Create(older.Id, new DateOnly(2026, 8, 20), MilestoneType.Production, "Antigo", "trecho antigo");
        _store.Milestones.Add(olderMilestone);
        NoteVersion newer = SeedVersion(number: "2026.001", version: "1.10", publishedOn: new DateOnly(2026, 10, 1));
        _analyzer.Returns("2026.001", Content(AiMilestone(MilestoneType.Production, "Texto que não está no PDF")));

        await CreateService().AnalyzePendingAsync(Options);

        Assert.Equal(AnalysisStatus.Completed, newer.AnalysisStatus);
        Assert.True(newer.RequiresMilestoneReview);
        Assert.DoesNotContain(_store.Milestones, m => m.NoteVersionId == newer.Id);
        Assert.Single(NoteAnalysisContentJson.Deserialize(_store.Analyses.Single(a => a.NoteVersionId == newer.Id).Content).UnverifiedMilestones);

        // O Cronograma continua com os marcos da versão anterior
        Assert.Equal([olderMilestone], MilestoneTimeline.Effective([older, newer], _store.Milestones));
    }

    [Fact]
    public async Task AnalyzePendingAsync_ReanalysisWithAllMilestonesUnverified_KeepsTheVersionsPreviousAiMilestones()
    {
        NoteVersion version = SeedVersion();
        await CreateService().AnalyzePendingAsync(Options);
        List<Milestone> previous = [.. _store.Milestones];
        version.MarkForReanalysis();
        _analyzer.Returns("2026.001", Content(AiMilestone(MilestoneType.Production, "Texto que não está no PDF")));

        await CreateService().AnalyzePendingAsync(Options);

        Assert.True(version.RequiresMilestoneReview);
        Assert.Equal(previous, _store.Milestones);
        Assert.Equal(previous, MilestoneTimeline.Effective([version], _store.Milestones));
    }

    [Fact]
    public async Task AnalyzePendingAsync_AnalysisWithoutAnyDates_DecidesEmptyAndReplacesPreviousAiMilestones()
    {
        NoteVersion version = SeedVersion();
        await CreateService().AnalyzePendingAsync(Options);
        version.MarkForReanalysis();
        _analyzer.Returns("2026.001", Content() with { Milestones = [] });

        await CreateService().AnalyzePendingAsync(Options);

        Assert.False(version.RequiresMilestoneReview);
        Assert.Empty(_store.Milestones);
        Assert.Empty(MilestoneTimeline.Effective([version], _store.Milestones));
    }

    [Fact]
    public async Task AnalyzePendingAsync_ExcerptWithHyphenationAndAccentDifferences_IsVerified()
    {
        SeedVersion();
        _downloader.Serve(PdfUrl("2026.001", "1.00"), "%PDF hifenizado");
        _extractor.Returns("%PDF hifenizado", "O ambiente de homolo-\ngação estará disponível em 01/09/2026.");
        _analyzer.Returns("2026.001", Content(
            AiMilestone(MilestoneType.Homologation, "ambiente de homologacao estara disponivel em 01/09/2026")));

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        Milestone milestone = Assert.Single(_store.Milestones);
        Assert.Equal("ambiente de homologacao estara disponivel em 01/09/2026", milestone.SourceExcerpt);
        Assert.Equal(0, summary.MilestonesUnverified);
    }

    [Fact]
    public async Task AnalyzePendingAsync_RemovesNullCharactersBeforeStoring()
    {
        SeedVersion();
        NoteAnalysisContent dirty = Content(AiMilestone(MilestoneType.Homologation, FakeNoteAnalyzer.HomologationExcerpt + "\0", description: "Homo\0logação"))
            with { Headline = "Novo\0 leiaute", KeyPoints = ["Ponto\0"] };
        _analyzer.Returns("2026.001", dirty);

        await CreateService().AnalyzePendingAsync(Options);

        string json = Assert.Single(_store.Analyses).Content;
        Assert.DoesNotContain("\\u0000", json, StringComparison.Ordinal);
        Assert.DoesNotContain('\0', json);
        Assert.Equal("Novo leiaute", NoteAnalysisContentJson.Deserialize(json).Headline);

        Milestone milestone = Assert.Single(_store.Milestones);
        Assert.Equal("Homologação", milestone.Description);
        Assert.Equal(FakeNoteAnalyzer.HomologationExcerpt, milestone.SourceExcerpt);
    }

    // ---------- Falhas ----------

    [Fact]
    public async Task AnalyzePendingAsync_TransientFailure_ReturnsVersionToPendingAndContinues()
    {
        NoteVersion unavailable = SeedVersion(number: "2026.001", publishedOn: new DateOnly(2026, 10, 2));
        NoteVersion other = SeedVersion(number: "2026.002", publishedOn: new DateOnly(2026, 10, 1));
        _analyzer.Throws("2026.001", new AnalysisFailedException("fora do ar", AnalysisFailureReason.ProviderUnavailable));

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        Assert.Equal(AnalysisStatus.Pending, unavailable.AnalysisStatus);
        Assert.Null(unavailable.AnalysisStartedAt);
        Assert.Equal(AnalysisStatus.Completed, other.AnalysisStatus);
        Assert.Single(_store.Analyses);
        Assert.Equal(1, summary.Retried);
        Assert.Equal(1, summary.Completed);
        Assert.Equal(0, summary.Failed);
        Assert.Equal(AnalysisRunStopReason.None, summary.StopReason);
    }

    [Fact]
    public async Task AnalyzePendingAsync_RateLimited_ReturnsVersionToPendingAndStopsTheRun()
    {
        NoteVersion limited = SeedVersion(number: "2026.001", publishedOn: new DateOnly(2026, 10, 2));
        NoteVersion next = SeedVersion(number: "2026.002", publishedOn: new DateOnly(2026, 10, 1));
        _analyzer.Throws("2026.001", new AnalysisFailedException("limite", AnalysisFailureReason.RateLimited, retryAfter: TimeSpan.FromMinutes(10)));

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        Assert.Equal(AnalysisStatus.Pending, limited.AnalysisStatus);
        Assert.Equal(AnalysisStatus.Pending, next.AnalysisStatus);
        Assert.Single(_analyzer.Requests);
        Assert.Empty(_store.Analyses);
        Assert.Equal(AnalysisRunStopReason.RateLimited, summary.StopReason);
        Assert.Equal(TimeSpan.FromMinutes(10), summary.RetryAfter);
        Assert.Equal(1, summary.Retried);
    }

    [Fact]
    public async Task AnalyzePendingAsync_NotConfigured_StopsQuietlyWithoutChangingVersions()
    {
        NoteVersion first = SeedVersion(number: "2026.001");
        NoteVersion second = SeedVersion(number: "2026.002");
        first.MarkForReanalysis();
        _analyzer.Throws("2026.001", new AnalysisFailedException("sem chave", AnalysisFailureReason.NotConfigured));
        _analyzer.Throws("2026.002", new AnalysisFailedException("sem chave", AnalysisFailureReason.NotConfigured));

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        Assert.All([first, second], version =>
        {
            Assert.Equal(AnalysisStatus.Pending, version.AnalysisStatus);
            Assert.Null(version.AnalysisStartedAt);
        });
        Assert.True(first.NeedsReanalysis);
        Assert.Single(_analyzer.Requests);
        Assert.Empty(_store.Analyses);
        Assert.Empty(_store.Milestones);
        Assert.Equal(AnalysisRunStopReason.NotConfigured, summary.StopReason);
        Assert.Equal(0, summary.Failed);
    }

    [Theory]
    [InlineData(AnalysisFailureReason.InvalidOutput)]
    [InlineData(AnalysisFailureReason.ContentBlocked)]
    [InlineData(AnalysisFailureReason.ProviderRejected)]
    [InlineData(AnalysisFailureReason.UnusableInput)]
    public async Task AnalyzePendingAsync_PermanentFailure_MarksFailedAndContinues(AnalysisFailureReason reason)
    {
        NoteVersion failing = SeedVersion(number: "2026.001", publishedOn: new DateOnly(2026, 10, 2));
        NoteVersion other = SeedVersion(number: "2026.002", publishedOn: new DateOnly(2026, 10, 1));
        _analyzer.Throws("2026.001", new AnalysisFailedException("falhou", reason));

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        Assert.Equal(AnalysisStatus.Failed, failing.AnalysisStatus);
        Assert.Equal(AnalysisStatus.Completed, other.AnalysisStatus);
        Assert.Equal(1, summary.Failed);
        Assert.Equal(1, summary.Completed);
    }

    [Fact]
    public async Task AnalyzePendingAsync_PdfThatIsNotAPdf_MarksFailed()
    {
        NoteVersion version = SeedVersion();
        _downloader.Fail(PdfUrl("2026.001", "1.00"), new InvalidDataException("não é PDF"));

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        Assert.Equal(AnalysisStatus.Failed, version.AnalysisStatus);
        Assert.Empty(_analyzer.Requests);
        Assert.Equal(1, summary.Failed);
    }

    [Fact]
    public async Task AnalyzePendingAsync_EncryptedPdf_MarksFailed()
    {
        NoteVersion version = SeedVersion();
        _downloader.Serve(PdfUrl("2026.001", "1.00"), "%PDF protegido");
        _extractor.Throws("%PDF protegido", new EncryptedPdfException("senha"));

        await CreateService().AnalyzePendingAsync(Options);

        Assert.Equal(AnalysisStatus.Failed, version.AnalysisStatus);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(null)]
    public async Task AnalyzePendingAsync_DownloadUnavailable_ReturnsVersionToPending(HttpStatusCode? status)
    {
        NoteVersion version = SeedVersion();
        _downloader.Fail(PdfUrl("2026.001", "1.00"), new HttpRequestException("portal fora do ar", null, status));

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        Assert.Equal(AnalysisStatus.Pending, version.AnalysisStatus);
        Assert.Equal(1, summary.Retried);
    }

    [Fact]
    public async Task AnalyzePendingAsync_PdfNotFound_MarksFailed()
    {
        NoteVersion version = SeedVersion();
        _downloader.Fail(PdfUrl("2026.001", "1.00"), new HttpRequestException("não encontrado", null, HttpStatusCode.NotFound));

        await CreateService().AnalyzePendingAsync(Options);

        Assert.Equal(AnalysisStatus.Failed, version.AnalysisStatus);
    }

    [Fact]
    public async Task AnalyzePendingAsync_UnexpectedErrorInOneVersion_DoesNotStopTheOthers()
    {
        NoteVersion broken = SeedVersion(number: "2026.001", publishedOn: new DateOnly(2026, 10, 2));
        NoteVersion other = SeedVersion(number: "2026.002", publishedOn: new DateOnly(2026, 10, 1));
        _downloader.Serve(PdfUrl("2026.001", "1.00"), "%PDF quebrado");
        _extractor.Throws("%PDF quebrado", new InvalidOperationException("bug"));

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        Assert.Equal(AnalysisStatus.Failed, broken.AnalysisStatus);
        Assert.Equal(AnalysisStatus.Completed, other.AnalysisStatus);
        Assert.Equal(1, summary.Failed);
        Assert.Equal(1, summary.Completed);
    }

    [Fact]
    public async Task AnalyzePendingAsync_SaveFailureOnOneVersion_ReturnsItToPendingAndDoesNotStopTheOthers()
    {
        NoteVersion failing = SeedVersion(number: "2026.001", publishedOn: new DateOnly(2026, 10, 2));
        NoteVersion other = SeedVersion(number: "2026.002", publishedOn: new DateOnly(2026, 10, 1));

        // Gravações: 1 = início da 1ª versão, 2 = resultado da 1ª versão (falha), 3 = devolução a Pending, 4 e 5 = 2ª versão
        _store.SaveFailuresAt[2] = new InvalidOperationException("banco caiu");

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        // Erro de persistência é transitório: a versão é recarregada (estado do banco: InProgress) e volta a Pending
        Assert.Equal(AnalysisStatus.Pending, failing.AnalysisStatus);
        Assert.Equal(1, failing.AnalysisAttempts);
        Assert.DoesNotContain(_store.Analyses, analysis => analysis.NoteVersionId == failing.Id);
        Assert.DoesNotContain(_store.Milestones, milestone => milestone.NoteVersionId == failing.Id);
        Assert.Equal(AnalysisStatus.Completed, other.AnalysisStatus);
        Assert.Single(_store.Analyses, analysis => analysis.NoteVersionId == other.Id);
        Assert.Equal(1, summary.Retried);
        Assert.Equal(0, summary.Failed);
        Assert.Equal(1, summary.Completed);
    }

    [Fact]
    public async Task AnalyzePendingAsync_ConflictOnSave_MarksFailed()
    {
        NoteVersion version = SeedVersion();
        _store.SaveFailuresAt[2] = new ConflictException("conflito");

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        Assert.Equal(AnalysisStatus.Failed, version.AnalysisStatus);
        Assert.Empty(_store.Analyses);
        Assert.Equal(1, summary.Failed);
    }

    // T-305: a versão mudou no banco entre a leitura e a gravação do resultado (xmin): conflito de concorrência é
    // transitório, a versão volta a Pending para nova tentativa e não vira Failed
    [Fact]
    public async Task AnalyzePendingAsync_ConcurrentChangeOnSave_ReturnsToPendingInsteadOfFailed()
    {
        NoteVersion version = SeedVersion();
        _store.SaveFailuresAt[2] = new ConflictException(ConflictMessages.ConcurrentChange, ConflictReason.ConcurrentChange);

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        Assert.Equal(AnalysisStatus.Pending, version.AnalysisStatus);
        Assert.Equal(1, version.AnalysisAttempts);
        Assert.Empty(_store.Analyses);
        Assert.Equal(1, summary.Retried);
        Assert.Equal(0, summary.Failed);
    }

    // T-305: conflito de concorrência na última tentativa permitida também esgota as tentativas (Failed)
    [Fact]
    public async Task AnalyzePendingAsync_ConcurrentChangeOnSaveAtLastAttempt_MarksFailed()
    {
        NoteVersion version = SeedVersion();
        _store.SaveFailuresAt[2] = new ConflictException(ConflictMessages.ConcurrentChange, ConflictReason.ConcurrentChange);

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options with { MaxAttempts = 1 });

        Assert.Equal(AnalysisStatus.Failed, version.AnalysisStatus);
        Assert.Equal(1, summary.Failed);
    }

    [Fact]
    public async Task AnalyzePendingAsync_SaveFailureAndFailedReturnToPending_LeavesTheVersionForStuckRecovery()
    {
        NoteVersion version = SeedVersion();
        _store.SaveFailuresAt[2] = new InvalidOperationException("banco caiu");
        _store.SaveFailuresAt[3] = new InvalidOperationException("banco ainda fora");

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        // Estado do banco: InProgress (o início foi gravado); a recuperação de análises presas resolve depois
        Assert.Equal(AnalysisStatus.InProgress, version.AnalysisStatus);
        Assert.Equal(1, summary.Retried);
    }

    [Fact]
    public async Task AnalyzePendingAsync_MilestoneQueryFailure_IsTransient()
    {
        NoteVersion version = SeedVersion();
        _store.MilestoneQueryFailure = new InvalidOperationException("consulta falhou");

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        Assert.Equal(AnalysisStatus.Pending, version.AnalysisStatus);
        Assert.Equal(1, summary.Retried);
        Assert.Empty(_store.Analyses);
    }

    [Fact]
    public async Task AnalyzePendingAsync_VersionLookupFailure_DoesNotStopTheOthers()
    {
        NoteVersion first = SeedVersion(number: "2026.001", publishedOn: new DateOnly(2026, 10, 2));
        NoteVersion other = SeedVersion(number: "2026.002", publishedOn: new DateOnly(2026, 10, 1));
        _store.VersionLookupFailure = new InvalidOperationException("banco caiu");

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        Assert.Equal(AnalysisStatus.Pending, first.AnalysisStatus);
        Assert.Equal(AnalysisStatus.Completed, other.AnalysisStatus);
        Assert.Equal(1, summary.Retried);
    }

    [Fact]
    public async Task AnalyzePendingAsync_DownloadTimeout_ReturnsVersionToPending()
    {
        NoteVersion version = SeedVersion();
        _downloader.Hang(PdfUrl("2026.001", "1.00"));

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options with { PdfTimeout = TimeSpan.FromMilliseconds(50) });

        Assert.Equal(AnalysisStatus.Pending, version.AnalysisStatus);
        Assert.Equal(1, summary.Retried);
        Assert.Empty(_analyzer.Requests);
    }

    [Fact]
    public async Task AnalyzePendingAsync_DownloadIOException_ReturnsVersionToPending()
    {
        NoteVersion version = SeedVersion();
        _downloader.Fail(PdfUrl("2026.001", "1.00"), new HttpIOException(HttpRequestError.ResponseEnded, "conexão caiu"));

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        Assert.Equal(AnalysisStatus.Pending, version.AnalysisStatus);
        Assert.Equal(1, summary.Retried);
    }

    // ---------- Limite de tentativas ----------

    [Fact]
    public async Task AnalyzePendingAsync_TransientFailureAfterMaxAttempts_MarksFailed()
    {
        NoteVersion version = SeedVersion();
        version.StartAnalysis(Now);
        version.ResetAnalysis();
        version.StartAnalysis(Now);
        version.ResetAnalysis();
        _analyzer.Throws("2026.001", new AnalysisFailedException("fora do ar", AnalysisFailureReason.ProviderUnavailable));

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options with { MaxAttempts = 3 });

        Assert.Equal(AnalysisStatus.Failed, version.AnalysisStatus);
        Assert.Equal(1, summary.Failed);
        Assert.Equal(0, summary.Retried);
    }

    [Fact]
    public async Task AnalyzePendingAsync_RateLimitDoesNotCountAsAnAttempt()
    {
        NoteVersion version = SeedVersion();
        _analyzer.Throws("2026.001", new AnalysisFailedException("limite", AnalysisFailureReason.RateLimited));

        await CreateService().AnalyzePendingAsync(Options with { MaxAttempts = 1 });

        Assert.Equal(AnalysisStatus.Pending, version.AnalysisStatus);
        Assert.Equal(0, version.AnalysisAttempts);
    }

    [Fact]
    public async Task AnalyzePendingAsync_StuckAnalysisAfterMaxAttempts_IsMarkedFailed()
    {
        NoteVersion stuck = SeedVersion();
        stuck.StartAnalysis(Now - TimeSpan.FromHours(2));

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options with { MaxAttempts = 1 });

        Assert.Equal(AnalysisStatus.Failed, stuck.AnalysisStatus);
        Assert.Equal(0, summary.Recovered);
        Assert.Equal(1, summary.Failed);
        Assert.Empty(_analyzer.Requests);
    }

    [Fact]
    public async Task AnalyzePendingAsync_SelectsFewerAttemptsFirst()
    {
        NoteVersion retried = SeedVersion(number: "2026.001", publishedOn: new DateOnly(2026, 10, 2));
        retried.StartAnalysis(Now);
        retried.ResetAnalysis();
        SeedVersion(number: "2026.002", publishedOn: new DateOnly(2026, 8, 1));

        await CreateService().AnalyzePendingAsync(Options with { MaxVersions = 1 });

        Assert.Equal("2026.002", Assert.Single(_analyzer.Requests).NoteNumber);
    }

    [Fact]
    public async Task AnalyzePendingAsync_CancellationDuringTheAnalysis_ReturnsVersionToPendingWithoutCountingTheAttempt()
    {
        NoteVersion version = SeedVersion();
        using CancellationTokenSource cancellation = new();
        _analyzer.BeforeAnalyze = cancellation.Cancel;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateService().AnalyzePendingAsync(Options, cancellation.Token));

        Assert.Equal(AnalysisStatus.Pending, version.AnalysisStatus);
        Assert.Equal(0, version.AnalysisAttempts);
        Assert.Equal(2, _store.SaveCount);
        Assert.Empty(_store.Analyses);
    }

    // T-304 (2ª revisão da T-303): o Worker recupera as análises presas mesmo com a análise por IA desligada
    [Fact]
    public async Task RecoverStuckAsync_ReturnsStuckVersionsToPendingOrFailedWithoutAnalyzing()
    {
        NoteVersion stuck = SeedVersion(number: "2026.001");
        stuck.StartAnalysis(Now - TimeSpan.FromHours(2));
        NoteVersion exhausted = SeedVersion(number: "2026.002");
        exhausted.StartAnalysis(Now - TimeSpan.FromHours(3));
        exhausted.ResetAnalysis();
        exhausted.StartAnalysis(Now - TimeSpan.FromHours(2));
        NoteVersion running = SeedVersion(number: "2026.003");
        running.StartAnalysis(Now - TimeSpan.FromMinutes(5));
        NoteVersion pending = SeedVersion(number: "2026.004");

        AnalysisRunSummary summary = await CreateService().RecoverStuckAsync(Options with { MaxAttempts = 2 });

        Assert.Equal(AnalysisStatus.Pending, stuck.AnalysisStatus);
        Assert.Equal(AnalysisStatus.Failed, exhausted.AnalysisStatus);
        Assert.Equal(AnalysisStatus.InProgress, running.AnalysisStatus);
        Assert.Equal(AnalysisStatus.Pending, pending.AnalysisStatus);
        Assert.Equal(1, summary.Recovered);
        Assert.Equal(1, summary.Failed);
        Assert.Equal(0, summary.Completed);
        Assert.Empty(_analyzer.Requests);
        Assert.Empty(_downloader.Downloads);
        Assert.Equal(1, _store.SaveCount);
    }

    [Fact]
    public async Task RecoverStuckAsync_NothingStuck_SavesNothing()
    {
        SeedVersion();

        AnalysisRunSummary summary = await CreateService().RecoverStuckAsync(Options);

        Assert.Equal(0, summary.Recovered);
        Assert.Equal(0, _store.SaveCount);
    }

    [Fact]
    public async Task RecoverStuckAsync_SaveFailure_IsLoggedAndReturnsEmpty()
    {
        NoteVersion stuck = SeedVersion();
        stuck.StartAnalysis(Now - TimeSpan.FromHours(2));
        _store.SaveFailures.Enqueue(new InvalidOperationException("banco caiu"));

        AnalysisRunSummary summary = await CreateService().RecoverStuckAsync(Options);

        Assert.Equal(0, summary.Recovered);
        Assert.Equal(AnalysisStatus.InProgress, stuck.AnalysisStatus);
    }

    [Fact]
    public async Task AnalyzePendingAsync_SaveFailureDuringStuckRecovery_KeepsGoing()
    {
        NoteVersion stuck = SeedVersion(number: "2026.001");
        stuck.StartAnalysis(Now - TimeSpan.FromHours(2));
        NoteVersion pending = SeedVersion(number: "2026.002");
        _store.SaveFailuresAt[1] = new InvalidOperationException("banco caiu");

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        // A gravação da recuperação falhou: a versão continua presa (estado do banco); as pendentes seguem
        Assert.Equal(0, summary.Recovered);
        Assert.Equal(AnalysisStatus.InProgress, stuck.AnalysisStatus);
        Assert.Equal(AnalysisStatus.Completed, pending.AnalysisStatus);
    }

    [Fact]
    public async Task AnalyzePendingAsync_EachVersionIsSavedSeparately()
    {
        SeedVersion(number: "2026.001");
        SeedVersion(number: "2026.002");

        await CreateService().AnalyzePendingAsync(Options);

        // Por versão: uma gravação do início (InProgress) e uma do resultado (análise + marcos + Completed)
        Assert.Equal(4, _store.SaveCount);
    }

    [Fact]
    public async Task AnalyzePendingAsync_CallerCancellation_Propagates()
    {
        SeedVersion();
        using CancellationTokenSource cancellation = new();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateService().AnalyzePendingAsync(Options, cancellation.Token));
    }

    // ---------- Seleção e recuperação ----------

    [Fact]
    public async Task AnalyzePendingAsync_RespectsTheLimitAndStartsWithTheMostRecent()
    {
        NoteVersion oldest = SeedVersion(number: "2026.001", publishedOn: new DateOnly(2026, 8, 1));
        NoteVersion newest = SeedVersion(number: "2026.002", publishedOn: new DateOnly(2026, 10, 1));
        NoteVersion middle = SeedVersion(number: "2026.003", publishedOn: new DateOnly(2026, 9, 1));

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options with { MaxVersions = 2 });

        Assert.Equal(["2026.002", "2026.003"], _analyzer.Requests.Select(request => request.NoteNumber));
        Assert.Equal(AnalysisStatus.Completed, newest.AnalysisStatus);
        Assert.Equal(AnalysisStatus.Completed, middle.AnalysisStatus);
        Assert.Equal(AnalysisStatus.Pending, oldest.AnalysisStatus);
        Assert.Equal(2, summary.Completed);
    }

    [Fact]
    public async Task AnalyzePendingAsync_IgnoresCompletedAndFailedVersions()
    {
        NoteVersion completed = SeedVersion(number: "2026.001");
        completed.StartAnalysis(Now);
        completed.CompleteAnalysis();
        NoteVersion failed = SeedVersion(number: "2026.002");
        failed.StartAnalysis(Now);
        failed.FailAnalysis();

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        Assert.Empty(_analyzer.Requests);
        Assert.Equal(0, summary.Completed);
    }

    [Fact]
    public async Task AnalyzePendingAsync_RecoversAnalysisStuckInProgressAndAnalyzesIt()
    {
        NoteVersion stuck = SeedVersion(number: "2026.001");
        stuck.StartAnalysis(Now - TimeSpan.FromHours(2));

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        Assert.Equal(1, summary.Recovered);
        Assert.Equal(AnalysisStatus.Completed, stuck.AnalysisStatus);
        Assert.Single(_store.Analyses);
    }

    [Fact]
    public async Task AnalyzePendingAsync_RecentAnalysisInProgress_IsLeftAlone()
    {
        NoteVersion running = SeedVersion(number: "2026.001");
        running.StartAnalysis(Now - TimeSpan.FromMinutes(5));

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        Assert.Equal(0, summary.Recovered);
        Assert.Equal(AnalysisStatus.InProgress, running.AnalysisStatus);
        Assert.Empty(_analyzer.Requests);
    }

    [Fact]
    public async Task AnalyzePendingAsync_RecoveryHappensEvenWhenTheAnalyzerIsNotConfigured()
    {
        NoteVersion stuck = SeedVersion(number: "2026.001");
        stuck.StartAnalysis(Now - TimeSpan.FromHours(2));
        _analyzer.Throws("2026.001", new AnalysisFailedException("sem chave", AnalysisFailureReason.NotConfigured));

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        // Volta a Pending: a coleta não fica forçando varreduras completas por causa de um InProgress eterno
        Assert.Equal(1, summary.Recovered);
        Assert.Equal(AnalysisStatus.Pending, stuck.AnalysisStatus);
    }

    [Theory]
    [InlineData(0, 30)]
    [InlineData(5, 0)]
    public async Task AnalyzePendingAsync_InvalidOptions_Throw(int maxVersions, int stuckAfterMinutes)
    {
        AnalysisRunOptions options = new(maxVersions, TimeSpan.FromMinutes(stuckAfterMinutes));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => CreateService().AnalyzePendingAsync(options));
    }

    // ---------- Reanálise e marcos de outras versões ----------

    [Fact]
    public async Task AnalyzePendingAsync_RevisedVersion_CreatesANewAnalysisAndReplacesItsAiMilestones()
    {
        NoteVersion version = SeedVersion();
        await CreateService().AnalyzePendingAsync(Options);
        Milestone corrected = _store.Milestones.Single(m => m.Type == MilestoneType.Production);
        corrected.Correct(new DateOnly(2026, 11, 1), MilestoneType.Production, "Produção corrigida");
        Milestone previousHomologation = _store.Milestones.Single(m => m.Type == MilestoneType.Homologation);

        version.Revise(new string('c', 64));
        _analyzer.Returns("2026.001", Content(
            AiMilestone(MilestoneType.Homologation, FakeNoteAnalyzer.HomologationExcerpt, day: 15, description: "Homologação nova"),
            AiMilestone(MilestoneType.Production, FakeNoteAnalyzer.ProductionExcerpt, day: 20, description: "Produção nova")));
        _time.Advance(TimeSpan.FromHours(1));

        AnalysisRunSummary summary = await CreateService().AnalyzePendingAsync(Options);

        Assert.Equal(AnalysisStatus.Completed, version.AnalysisStatus);
        Assert.False(version.NeedsReanalysis);
        Assert.Equal(2, _store.Analyses.Count);
        Assert.Equal(Now + TimeSpan.FromHours(1), _store.Analyses[^1].GeneratedAt);

        // O marco da IA não corrigido é substituído; o corrigido à mão fica e vence o novo marco do mesmo tipo
        Assert.DoesNotContain(previousHomologation, _store.Milestones);
        Assert.Contains(corrected, _store.Milestones);
        Assert.Equal(2, _store.Milestones.Count);
        Assert.Equal("Homologação nova", Assert.Single(_store.Milestones, m => m.Type == MilestoneType.Homologation).Description);
        Assert.Equal("Produção corrigida", Assert.Single(_store.Milestones, m => m.Type == MilestoneType.Production).Description);
        Assert.Equal(1, summary.MilestonesCreated);
    }

    // Review da T-303: o marco humano só bloqueia o marco da IA equivalente (mesmo trecho, ou mesmo tipo e data), não o tipo todo
    [Fact]
    public async Task AnalyzePendingAsync_HandMadeMilestone_BlocksOnlyTheAiMilestoneWithTheSameTypeAndDate()
    {
        NoteVersion version = SeedVersion();
        Milestone manual = Milestone.Create(version.Id, new DateOnly(2026, 9, 1), MilestoneType.Homologation, "Cadastrado à mão", null);
        _store.Milestones.Add(manual);
        _downloader.Serve(PdfUrl("2026.001", "1.00"), "%PDF dois grupos");
        _extractor.Returns("%PDF dois grupos", "Homologação grupo A em 01/09/2026. Homologação grupo B em 15/09/2026.");
        _analyzer.Returns("2026.001", Content(
            AiMilestone(MilestoneType.Homologation, "Homologação grupo A em 01/09/2026", day: 1, description: "Grupo A"),
            AiMilestone(MilestoneType.Homologation, "Homologação grupo B em 15/09/2026", day: 15, description: "Grupo B")));

        await CreateService().AnalyzePendingAsync(Options);

        Assert.Contains(manual, _store.Milestones);
        Assert.Equal(2, _store.Milestones.Count);
        Assert.Single(_store.Milestones, m => m.Description == "Grupo B");
        Assert.DoesNotContain(_store.Milestones, m => m.Description == "Grupo A");
    }

    [Fact]
    public async Task AnalyzePendingAsync_CorrectedMilestone_BlocksOnlyTheAiMilestoneWithTheSameExcerpt()
    {
        NoteVersion version = SeedVersion();
        _downloader.Serve(PdfUrl("2026.001", "1.00"), "%PDF dois grupos");
        _extractor.Returns("%PDF dois grupos", "Homologação grupo A em 01/09/2026. Homologação grupo B em 15/09/2026.");
        Milestone corrected = Milestone.Create(version.Id, new DateOnly(2026, 9, 1), MilestoneType.Homologation, "Grupo A", "HOMOLOGACAO grupo A em 01/09/2026");
        corrected.Correct(new DateOnly(2026, 9, 2), MilestoneType.Homologation, "Grupo A corrigido");
        _store.Milestones.Add(corrected);
        _analyzer.Returns("2026.001", Content(
            AiMilestone(MilestoneType.Homologation, "Homologação grupo A em 01/09/2026", day: 1, description: "Grupo A"),
            AiMilestone(MilestoneType.Homologation, "Homologação grupo B em 15/09/2026", day: 15, description: "Grupo B")));

        await CreateService().AnalyzePendingAsync(Options);

        Assert.Equal(2, _store.Milestones.Count);
        Assert.Contains(corrected, _store.Milestones);
        Assert.Single(_store.Milestones, m => m.Description == "Grupo B");
    }

    [Fact]
    public async Task AnalyzePendingAsync_NewVersion_DoesNotTouchMilestonesOfOlderVersions()
    {
        NoteVersion older = SeedVersion(number: "2026.001", version: "1.00", publishedOn: new DateOnly(2026, 8, 1));
        older.StartAnalysis(Now);
        older.CompleteAnalysis();
        Milestone olderMilestone = Milestone.Create(older.Id, new DateOnly(2026, 8, 20), MilestoneType.Homologation, "Antigo", "trecho antigo");
        olderMilestone.Correct(new DateOnly(2026, 8, 21), MilestoneType.Homologation, "Antigo corrigido");
        _store.Milestones.Add(olderMilestone);
        NoteVersion newer = SeedVersion(number: "2026.001", version: "1.10", publishedOn: new DateOnly(2026, 10, 1));

        await CreateService().AnalyzePendingAsync(Options);

        Assert.Contains(olderMilestone, _store.Milestones);
        Assert.Equal("Antigo corrigido", olderMilestone.Description);
        Assert.Equal(2, _store.Milestones.Count(m => m.NoteVersionId == newer.Id));
        Assert.Equal(AnalysisStatus.Completed, newer.AnalysisStatus);
    }

    // ---------- JSON ----------

    [Fact]
    public void NoteAnalysisContentJson_RoundTripsAndWritesReadableValues()
    {
        NoteAnalysisContent content = Content();

        string json = NoteAnalysisContentJson.Serialize(content);
        NoteAnalysisContent back = NoteAnalysisContentJson.Deserialize(json);

        using JsonDocument document = JsonDocument.Parse(json);
        Assert.Equal("high", document.RootElement.GetProperty("impact").GetString());
        Assert.Equal("homologation", document.RootElement.GetProperty("milestones")[0].GetProperty("type").GetString());
        Assert.Equal("2026-09-01", document.RootElement.GetProperty("milestones")[0].GetProperty("date").GetString());
        Assert.Equal(content.Headline, back.Headline);
        Assert.Equal(content.Milestones, back.Milestones);
        Assert.Equal(content.KeyPoints, back.KeyPoints);
        Assert.Empty(back.UnverifiedMilestones);
    }
}
