using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using NtRadar.Application.Common;
using NtRadar.Application.Features.Collection;
using NtRadar.Application.Tests.Fakes;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Application.Tests.Features.Collection;

// Caso de uso da coleta (T-205): scrapers isolados, download só do que mudou e gravação das versões novas
public class CollectionServiceTests
{
    private static readonly DateOnly PublishedOn = new(2026, 10, 1);
    private static readonly Uri PdfUrl = new("https://example.com/nt-2026-007-v1-00.pdf");

    private readonly InMemoryStore _store = new();
    private readonly FakePdfDownloader _downloader = new();
    private readonly Category _nfe;

    public CollectionServiceTests()
    {
        _nfe = _store.SeedCategory("NFE", "NF-e/NFC-e");
    }

    private static CollectedPublication Publication(
        string number = "2026.007",
        string? version = "1.00",
        string category = "NFE",
        Uri? pdfUrl = null,
        DateOnly? publishedOn = null)
    {
        return new CollectedPublication(
            Number: number,
            Version: version,
            PublishedOn: publishedOn ?? PublishedOn,
            PdfUrl: pdfUrl ?? PdfUrl,
            CategoryCode: category,
            Title: "Nota Técnica " + number);
    }

    // Semeia uma NT gravada com uma versão (hash do conteúdo padrão da URL, salvo indicação)
    private NoteVersion SeedVersion(
        string number = "2026.007",
        string? version = "1.00",
        Uri? pdfUrl = null,
        DateOnly? publishedOn = null,
        string? sha256 = "default")
    {
        Uri url = pdfUrl ?? PdfUrl;
        TechnicalNote note = _store.Notes.SingleOrDefault(n => n.Number == number)
            ?? TechnicalNote.Create(number, "Nota Técnica " + number, _nfe.Id);
        if (!_store.Notes.Contains(note))
        {
            _store.Notes.Add(note);
        }

        string? hash = sha256 == "default" ? FakePdfDownloader.DefaultHash(url) : sha256;
        NoteVersion noteVersion = NoteVersion.Create(note.Id, version, publishedOn ?? PublishedOn, url, hash);
        _store.Versions.Add(noteVersion);
        return noteVersion;
    }

    private CollectionService CreateService(params INoteSourceScraper[] scrapers)
    {
        return new CollectionService(scrapers, _downloader, _store, _store, _store, _store, NullLogger<CollectionService>.Instance);
    }

    private static CollectionRunOptions Options(bool fullSweep = false)
    {
        return new CollectionRunOptions(fullSweep);
    }

    [Fact]
    public async Task RunAsync_NewNote_CreatesNoteAndVersionWithHash()
    {
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication()));

        CollectionSummary summary = await service.RunAsync(Options());

        TechnicalNote note = Assert.Single(_store.Notes);
        Assert.Equal("2026.007", note.Number);
        Assert.Equal(_nfe.Id, note.CategoryId);
        NoteVersion version = Assert.Single(_store.Versions);
        Assert.Equal(note.Id, version.TechnicalNoteId);
        Assert.Equal("1.00", version.Version);
        Assert.Equal(PdfUrl, version.PdfUrl);
        Assert.Equal(PublishedOn, version.PublishedOn);
        Assert.Equal(FakePdfDownloader.DefaultHash(PdfUrl), version.PdfSha256);

        SourceCollectionResult source = Assert.Single(summary.Sources);
        Assert.Equal("nfe", source.SourceName);
        Assert.True(source.Succeeded);
        Assert.Equal(1, source.Collected);
        Assert.Equal(1, source.NewNotes);
        Assert.Equal(0, source.NewVersions);
        Assert.Equal(0, source.Failures);
    }

    [Fact]
    public async Task RunAsync_NewVersion_IsAddedToExistingNote()
    {
        NoteVersion existing = SeedVersion(version: "1.00");
        Uri newUrl = new("https://example.com/nt-2026-007-v1-10.pdf");
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication(), Publication(version: "1.10", pdfUrl: newUrl)));

        CollectionSummary summary = await service.RunAsync(Options());

        Assert.Single(_store.Notes);
        NoteVersion added = Assert.Single(_store.Versions, v => v.Version == "1.10");
        Assert.Equal(existing.TechnicalNoteId, added.TechnicalNoteId);
        Assert.Equal(FakePdfDownloader.DefaultHash(newUrl), added.PdfSha256);
        Assert.Equal([newUrl], _downloader.Downloads);

        SourceCollectionResult source = Assert.Single(summary.Sources);
        Assert.Equal(2, source.Collected);
        Assert.Equal(1, source.NewVersions);
        Assert.Equal(1, source.Unchanged);
        Assert.Equal(0, source.NewNotes);
    }

    [Fact]
    public async Task RunAsync_KnownVersionWithSameUrlAndDate_IsUnchangedWithoutDownload()
    {
        SeedVersion();
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication()));

        CollectionSummary summary = await service.RunAsync(Options());

        Assert.Empty(_downloader.Downloads);
        Assert.Single(_store.Versions);
        Assert.Equal(1, Assert.Single(summary.Sources).Unchanged);
    }

    [Fact]
    public async Task RunAsync_KnownVersionWithChangedUrl_DownloadsAndUpdatesSource()
    {
        NoteVersion existing = SeedVersion();
        Uri movedUrl = new("https://example.com/nova-url.pdf");
        _downloader.Serve(movedUrl, "%PDF-1.4 " + PdfUrl);
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication(pdfUrl: movedUrl)));

        CollectionSummary summary = await service.RunAsync(Options());

        // Mesmo PDF em outra URL: nada muda na análise, mas a URL nova é guardada para não baixar de novo
        Assert.Equal([movedUrl], _downloader.Downloads);
        Assert.Equal(movedUrl, existing.PdfUrl);
        Assert.False(existing.NeedsReanalysis);
        Assert.Equal(1, Assert.Single(summary.Sources).Unchanged);
    }

    [Fact]
    public async Task RunAsync_KnownVersionWithChangedDate_Downloads()
    {
        NoteVersion existing = SeedVersion();
        DateOnly republishedOn = new(2026, 10, 9);
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication(publishedOn: republishedOn)));

        await service.RunAsync(Options());

        Assert.Equal([PdfUrl], _downloader.Downloads);
        Assert.Equal(republishedOn, existing.PublishedOn);
    }

    [Fact]
    public async Task RunAsync_FullSweep_DownloadsAllKnownVersions()
    {
        SeedVersion(version: "1.00");
        Uri otherUrl = new("https://example.com/nt-2026-007-v1-10.pdf");
        SeedVersion(version: "1.10", pdfUrl: otherUrl);
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication(), Publication(version: "1.10", pdfUrl: otherUrl)));

        CollectionSummary summary = await service.RunAsync(Options(fullSweep: true));

        Assert.Equal([PdfUrl, otherUrl], _downloader.Downloads);
        Assert.Equal(2, Assert.Single(summary.Sources).Unchanged);
    }

    [Fact]
    public async Task RunAsync_RepublishedPdf_RevisesVersionAndMarksForReanalysis()
    {
        NoteVersion existing = SeedVersion();
        existing.StartAnalysis(DateTimeOffset.UtcNow);
        existing.CompleteAnalysis();
        _downloader.Serve(PdfUrl, "%PDF-1.4 corrigido");
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication()));

        CollectionSummary summary = await service.RunAsync(Options(fullSweep: true));

        Assert.Equal(PdfHash.Compute("%PDF-1.4 corrigido"u8), existing.PdfSha256);
        Assert.True(existing.NeedsReanalysis);
        Assert.Equal(AnalysisStatus.Pending, existing.AnalysisStatus);
        Assert.Single(_store.Versions);
        Assert.Equal(1, Assert.Single(summary.Sources).Revised);
    }

    [Fact]
    public async Task RunAsync_RevisionWithAnalysisInProgress_IsSkippedAndOthersContinue()
    {
        NoteVersion existing = SeedVersion();
        existing.StartAnalysis(DateTimeOffset.UtcNow);
        string originalHash = existing.PdfSha256!;
        _downloader.Serve(PdfUrl, "%PDF-1.4 corrigido");
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication(), Publication(number: "2026.008")));

        CollectionSummary summary = await service.RunAsync(Options(fullSweep: true));

        // A análise em andamento impede a revisão agora; o resumo informa a revisão adiada para o Worker
        // forçar a varredura completa na próxima execução
        Assert.Equal(originalHash, existing.PdfSha256);
        Assert.Equal(AnalysisStatus.InProgress, existing.AnalysisStatus);
        Assert.Contains(_store.Notes, n => n.Number == "2026.008");

        SourceCollectionResult source = Assert.Single(summary.Sources);
        Assert.Equal(0, source.Revised);
        Assert.Equal(1, source.Deferred);
        Assert.Equal(0, source.Failures);
        Assert.Equal(1, source.NewNotes);
        Assert.Equal(1, summary.DeferredRevisions);
    }

    // T-305: a análise mudou a versão entre a leitura e a gravação da revisão (xmin): a revisão é adiada (Deferred),
    // para o Worker forçar a varredura completa e refazê-la; sem isso o hash novo nunca seria gravado
    [Fact]
    public async Task RunAsync_RevisionWithConcurrentChange_IsDeferredNotFailure()
    {
        NoteVersion existing = SeedVersion();
        existing.StartAnalysis(DateTimeOffset.UtcNow);
        existing.CompleteAnalysis();
        string originalHash = existing.PdfSha256!;
        _downloader.Serve(PdfUrl, "%PDF-1.4 corrigido");
        _store.SaveFailures.Enqueue(new ConflictException(ConflictMessages.ConcurrentChange, ConflictReason.ConcurrentChange));
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication(), Publication(number: "2026.008")));

        CollectionSummary summary = await service.RunAsync(Options(fullSweep: true));

        Assert.Equal(originalHash, existing.PdfSha256);
        Assert.Contains(_store.Notes, n => n.Number == "2026.008");
        SourceCollectionResult source = Assert.Single(summary.Sources);
        Assert.Equal(0, source.Revised);
        Assert.Equal(1, source.Deferred);
        Assert.Equal(0, source.Failures);
        Assert.Equal(1, summary.DeferredRevisions);
    }

    // T-305 (sugestão da revisão): alteração concorrente ao gravar o hash ou a URL nova também é adiada (Deferred),
    // não contada como falha; a varredura completa da próxima execução refaz a gravação
    [Fact]
    public async Task RunAsync_HashRecordWithConcurrentChange_IsDeferredNotFailure()
    {
        NoteVersion existing = SeedVersion(sha256: null);
        _store.SaveFailures.Enqueue(new ConflictException(ConflictMessages.ConcurrentChange, ConflictReason.ConcurrentChange));
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication()));

        CollectionSummary summary = await service.RunAsync(Options());

        Assert.Null(existing.PdfSha256);
        SourceCollectionResult source = Assert.Single(summary.Sources);
        Assert.Equal(0, source.HashRecorded);
        Assert.Equal(1, source.Deferred);
        Assert.Equal(0, source.Failures);
    }

    [Fact]
    public async Task RunAsync_ListingUpdateWithConcurrentChange_IsDeferredNotFailure()
    {
        NoteVersion existing = SeedVersion();
        Uri movedUrl = new("https://example.com/nova-url.pdf");
        _downloader.Serve(movedUrl, "%PDF-1.4 " + PdfUrl);
        _store.SaveFailures.Enqueue(new ConflictException(ConflictMessages.ConcurrentChange, ConflictReason.ConcurrentChange));
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication(pdfUrl: movedUrl)));

        CollectionSummary summary = await service.RunAsync(Options());

        Assert.Equal(PdfUrl, existing.PdfUrl);
        SourceCollectionResult source = Assert.Single(summary.Sources);
        Assert.Equal(0, source.Unchanged);
        Assert.Equal(1, source.Deferred);
        Assert.Equal(0, source.Failures);
    }

    [Fact]
    public async Task RunAsync_NoDeferredRevision_SummaryReportsZero()
    {
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication()));

        CollectionSummary summary = await service.RunAsync(Options());

        Assert.Equal(0, summary.DeferredRevisions);
    }

    [Fact]
    public async Task RunAsync_RevisionWithInvalidListingData_LeavesVersionUntouched()
    {
        // Dados da listagem inválidos (URL não http) são recusados antes do Revise: nada fica alterado pela metade
        NoteVersion existing = SeedVersion();
        string originalHash = existing.PdfSha256!;
        Uri invalidUrl = new("ftp://example.com/nt.pdf");
        _downloader.Serve(invalidUrl, "%PDF-1.4 corrigido");
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication(pdfUrl: invalidUrl)));

        CollectionSummary summary = await service.RunAsync(Options());

        Assert.Equal(originalHash, existing.PdfSha256);
        Assert.False(existing.NeedsReanalysis);
        Assert.Equal(PdfUrl, existing.PdfUrl);
        Assert.Equal(1, Assert.Single(summary.Sources).Failures);
    }

    [Fact]
    public async Task RunAsync_HashRecordWithInvalidListingData_LeavesVersionUntouched()
    {
        NoteVersion existing = SeedVersion(sha256: null);
        Uri invalidUrl = new("ftp://example.com/nt.pdf");
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication(pdfUrl: invalidUrl)));

        CollectionSummary summary = await service.RunAsync(Options());

        Assert.Null(existing.PdfSha256);
        Assert.Equal(PdfUrl, existing.PdfUrl);
        Assert.Equal(1, Assert.Single(summary.Sources).Failures);
    }

    [Fact]
    public async Task RunAsync_KnownVersionWithoutHash_RecordsHashWithoutReanalysis()
    {
        NoteVersion existing = SeedVersion(sha256: null);
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication()));

        CollectionSummary summary = await service.RunAsync(Options());

        // Sem hash gravado (cadastro manual) o PDF é baixado mesmo sem varredura completa
        Assert.Equal([PdfUrl], _downloader.Downloads);
        Assert.Equal(FakePdfDownloader.DefaultHash(PdfUrl), existing.PdfSha256);
        Assert.False(existing.NeedsReanalysis);
        Assert.Equal(1, Assert.Single(summary.Sources).HashRecorded);
    }

    [Fact]
    public async Task RunAsync_UnknownCategory_IsSkippedAndOthersProcessed()
    {
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication(category: "XYZ"), Publication(number: "2026.008")));

        CollectionSummary summary = await service.RunAsync(Options());

        TechnicalNote note = Assert.Single(_store.Notes);
        Assert.Equal("2026.008", note.Number);
        Assert.Single(_downloader.Downloads);

        SourceCollectionResult source = Assert.Single(summary.Sources);
        Assert.Equal(2, source.Collected);
        Assert.Equal(1, source.Skipped);
        Assert.Equal(1, source.NewNotes);
    }

    [Fact]
    public async Task RunAsync_CategoryCodeIsCaseInsensitive()
    {
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication(category: "nfe")));

        await service.RunAsync(Options());

        Assert.Equal(_nfe.Id, Assert.Single(_store.Notes).CategoryId);
    }

    [Fact]
    public async Task RunAsync_FailingScraper_DoesNotStopTheOthers()
    {
        FakeScraper broken = FakeScraper.Throwing("quebrado", new HttpRequestException("portal fora do ar"));
        FakeScraper healthy = FakeScraper.Returning("nfe", Publication());
        CollectionService service = CreateService(broken, healthy);

        CollectionSummary summary = await service.RunAsync(Options());

        Assert.Equal(2, summary.Sources.Count);
        Assert.False(summary.Sources[0].Succeeded);
        Assert.Contains("portal fora do ar", summary.Sources[0].Error);
        Assert.True(summary.Sources[1].Succeeded);
        Assert.Equal(1, summary.Sources[1].NewNotes);
        Assert.Single(_store.Notes);
    }

    [Fact]
    public async Task RunAsync_HangingScraper_TimesOutAndOthersContinue()
    {
        CollectionService service = CreateService(FakeScraper.Hanging("lento"), FakeScraper.Returning("nfe", Publication()));
        CollectionRunOptions options = new(FullSweep: false) { SourceTimeout = TimeSpan.FromMilliseconds(100) };

        CollectionSummary summary = await service.RunAsync(options);

        Assert.False(summary.Sources[0].Succeeded);
        Assert.True(summary.Sources[1].Succeeded);
        Assert.Single(_store.Notes);
    }

    [Fact]
    public async Task RunAsync_DownloadFailure_IsCountedAndOthersContinue()
    {
        _downloader.Fail(PdfUrl, new InvalidDataException("não é PDF"));
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication(), Publication(number: "2026.008", pdfUrl: new Uri("https://example.com/b.pdf"))));

        CollectionSummary summary = await service.RunAsync(Options());

        Assert.Equal("2026.008", Assert.Single(_store.Notes).Number);
        SourceCollectionResult source = Assert.Single(summary.Sources);
        Assert.Equal(1, source.Failures);
        Assert.Equal(1, source.NewNotes);
        Assert.True(source.Succeeded);
    }

    [Fact]
    public async Task RunAsync_HangingDownload_TimesOutPerPdf()
    {
        _downloader.Hang(PdfUrl);
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication(), Publication(number: "2026.008", pdfUrl: new Uri("https://example.com/b.pdf"))));
        CollectionRunOptions options = new(FullSweep: false) { PdfTimeout = TimeSpan.FromMilliseconds(100) };

        CollectionSummary summary = await service.RunAsync(options);

        Assert.Equal("2026.008", Assert.Single(_store.Notes).Number);
        Assert.Equal(1, Assert.Single(summary.Sources).Failures);
    }

    [Fact]
    public async Task RunAsync_NewVersionAfterFailedNewNote_CreatesTheNote()
    {
        // A 1ª versão de uma NT nova falhou no download; a 2ª ainda cria a NT (a 1ª entra na próxima execução)
        _downloader.Fail(PdfUrl, new HttpRequestException("404"));
        Uri secondUrl = new("https://example.com/nt-2026-007-v1-10.pdf");
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication(), Publication(version: "1.10", pdfUrl: secondUrl)));

        CollectionSummary summary = await service.RunAsync(Options());

        Assert.Single(_store.Notes);
        Assert.Equal("1.10", Assert.Single(_store.Versions).Version);
        SourceCollectionResult source = Assert.Single(summary.Sources);
        Assert.Equal(1, source.NewNotes);
        Assert.Equal(1, source.Failures);
    }

    [Fact]
    public async Task RunAsync_ConflictOnSave_IsLoggedAndOthersContinue()
    {
        _store.SaveFailures.Enqueue(new ConflictException(ConflictMessages.TechnicalNoteNumber));
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication(), Publication(number: "2026.008", pdfUrl: new Uri("https://example.com/b.pdf"))));

        CollectionSummary summary = await service.RunAsync(Options());

        Assert.Equal("2026.008", Assert.Single(_store.Notes).Number);
        SourceCollectionResult source = Assert.Single(summary.Sources);
        Assert.Equal(1, source.Failures);
        Assert.Equal(1, source.NewNotes);
    }

    [Fact]
    public async Task RunAsync_DuplicatesInBatch_KeepMostRecentPublication()
    {
        Uri olderUrl = new("https://example.com/antiga.pdf");
        Uri newerUrl = new("https://example.com/corrigida.pdf");
        CollectionService service = CreateService(FakeScraper.Returning(
            "nfe",
            Publication(pdfUrl: olderUrl, publishedOn: new DateOnly(2026, 9, 1)),
            Publication(pdfUrl: newerUrl, publishedOn: new DateOnly(2026, 10, 5))));

        CollectionSummary summary = await service.RunAsync(Options());

        NoteVersion version = Assert.Single(_store.Versions);
        Assert.Equal(newerUrl, version.PdfUrl);
        Assert.Equal(new DateOnly(2026, 10, 5), version.PublishedOn);
        Assert.Equal([newerUrl], _downloader.Downloads);
        Assert.Equal(2, Assert.Single(summary.Sources).Collected);
    }

    [Fact]
    public async Task RunAsync_SourcesSeeVersionsRecordedByPreviousSources()
    {
        // Duas fontes publicando a mesma NT: a segunda enxerga o que a primeira gravou e não duplica
        CollectionService service = CreateService(FakeScraper.Returning("a", Publication()), FakeScraper.Returning("b", Publication()));

        CollectionSummary summary = await service.RunAsync(Options());

        Assert.Single(_store.Versions);
        Assert.Equal(1, summary.Sources[1].Unchanged);
    }

    [Fact]
    public async Task RunAsync_CallerCancellation_Propagates()
    {
        using CancellationTokenSource cancellation = new();
        FakeScraper cancelling = new("nfe", _ =>
        {
            cancellation.Cancel();
            cancellation.Token.ThrowIfCancellationRequested();
            return Task.FromResult<IReadOnlyList<CollectedPublication>>([]);
        });
        FakeScraper next = FakeScraper.Returning("outra", Publication());
        CollectionService service = CreateService(cancelling, next);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RunAsync(Options(), cancellation.Token));
        Assert.Equal(0, next.Calls);
    }

    // T-702: mesmo PDF (hash) já gravado sob outro número/versão não vira NT/versão nova
    [Fact]
    public async Task RunAsync_NewVersionWithHashOfStoredVersionOfAnotherNote_IsDuplicateByHash()
    {
        SeedVersion(number: "2026.001", version: "1.01");
        Uri sameContentUrl = new("https://example.com/copia.pdf");
        _downloader.Serve(sameContentUrl, Encoding.ASCII.GetString(FakePdfDownloader.DefaultContent(PdfUrl)));
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication(number: "2026.002", version: "1.0", pdfUrl: sameContentUrl)));

        CollectionSummary summary = await service.RunAsync(Options());

        Assert.Single(_store.Notes);
        Assert.Single(_store.Versions);
        SourceCollectionResult source = Assert.Single(summary.Sources);
        Assert.Equal(1, source.DuplicateByHash);
        Assert.Equal(0, source.NewNotes);
        Assert.Equal(0, source.NewVersions);
        Assert.Equal(0, source.Failures);
    }

    [Fact]
    public async Task RunAsync_NewVersionWithHashOfSameNoteVersion_IsDuplicateByHash()
    {
        SeedVersion(version: "1.01");
        Uri sameContentUrl = new("https://example.com/v1-1.pdf");
        _downloader.Serve(sameContentUrl, Encoding.ASCII.GetString(FakePdfDownloader.DefaultContent(PdfUrl)));
        CollectionService service = CreateService(FakeScraper.Returning("nfe", Publication(version: "1.10", pdfUrl: sameContentUrl)));

        CollectionSummary summary = await service.RunAsync(Options());

        Assert.Single(_store.Versions);
        Assert.Equal(1, Assert.Single(summary.Sources).DuplicateByHash);
    }

    [Fact]
    public async Task RunAsync_SameHashInOtherCategory_IsNotDuplicate()
    {
        _store.SeedCategory("CTE", "CT-e");
        SeedVersion();
        Uri sameContentUrl = new("https://example.com/cte.pdf");
        _downloader.Serve(sameContentUrl, Encoding.ASCII.GetString(FakePdfDownloader.DefaultContent(PdfUrl)));
        CollectionService service = CreateService(FakeScraper.Returning("cte", Publication(category: "CTE", pdfUrl: sameContentUrl)));

        CollectionSummary summary = await service.RunAsync(Options());

        Assert.Equal(2, _store.Versions.Count);
        SourceCollectionResult source = Assert.Single(summary.Sources);
        Assert.Equal(0, source.DuplicateByHash);
        Assert.Equal(1, source.NewNotes);
    }

    [Fact]
    public async Task RunAsync_SameHashTwiceInBatch_KeepsOnlyTheFirst()
    {
        Uri firstUrl = new("https://example.com/a.pdf");
        Uri secondUrl = new("https://example.com/b.pdf");
        _downloader.Serve(firstUrl, "%PDF-1.4 mesmo");
        _downloader.Serve(secondUrl, "%PDF-1.4 mesmo");
        CollectionService service = CreateService(FakeScraper.Returning(
            "nfe",
            Publication(number: "2026.010", version: "1.0", pdfUrl: firstUrl),
            Publication(number: "2026.011", version: "1.00", pdfUrl: secondUrl)));

        CollectionSummary summary = await service.RunAsync(Options());

        TechnicalNote note = Assert.Single(_store.Notes);
        Assert.Equal("2026.010", note.Number);
        Assert.Single(_store.Versions);
        SourceCollectionResult source = Assert.Single(summary.Sources);
        Assert.Equal(1, source.NewNotes);
        Assert.Equal(1, source.DuplicateByHash);
    }

    [Fact]
    public async Task RunAsync_DuplicateByHash_LogsTheMatchedStoredVersion()
    {
        SeedVersion(number: "2026.001", version: "1.01");
        Uri sameContentUrl = new("https://example.com/copia.pdf");
        _downloader.Serve(sameContentUrl, Encoding.ASCII.GetString(FakePdfDownloader.DefaultContent(PdfUrl)));
        ListLogger logger = new();
        CollectionService service = new([FakeScraper.Returning("nfe", Publication(number: "2026.002", version: "1.0", pdfUrl: sameContentUrl))],
            _downloader, _store, _store, _store, _store, logger);

        await service.RunAsync(Options());

        string message = Assert.Single(logger.Messages, m => m.Contains("idêntico"));
        Assert.Contains("2026.001", message);
        Assert.Contains("1.01", message);
    }

    private sealed class ListLogger : Microsoft.Extensions.Logging.ILogger<CollectionService>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Messages.Add(formatter(state, exception));
        }
    }
}
