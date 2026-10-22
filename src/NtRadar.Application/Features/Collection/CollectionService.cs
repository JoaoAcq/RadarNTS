using Microsoft.Extensions.Logging;
using NtRadar.Application.Common;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;

namespace NtRadar.Application.Features.Collection;

// Coleta (T-205): executa cada scraper isoladamente e grava as NTs/versões novas
//
// Por fonte: coleta (com timeout) -> descarta categorias desconhecidas -> carrega as versões conhecidas ->
// VersionChangeDetector.Classify -> para cada publicação, baixa o PDF só quando precisa (NT/versão nova, versão
// conhecida sem hash, URL/data mudou, ou varredura completa) -> VersionChangeDetector.Resolve -> grava.
//
// Isolamento: a falha de uma fonte (exceção ou timeout do scraper) fica no resumo e as demais seguem; a falha de uma
// publicação (download, regra do domínio, ConflictException na gravação) também não interrompe as outras.
// Cada publicação é gravada no seu próprio SaveChanges, para que um item ruim não perca o lote; o IUnitOfWork
// desanexa as entidades depois de uma gravação recusada. Só o cancelamento do chamador é propagado.
//
// Numa versão já gravada, os dados da listagem (data/URL) são validados antes de Revise/SetPdfHash
// (NoteVersion.EnsureValidPublication), para que nenhuma recusa deixe a entidade rastreada alterada pela metade.
// Revisão adiada (análise em andamento) conta em Deferred: o Worker força a varredura completa na próxima execução.
public sealed class CollectionService(
    IEnumerable<INoteSourceScraper> scrapers,
    IPdfDownloader pdfDownloader,
    ICategoryRepository categories,
    ITechnicalNoteRepository notes,
    INoteVersionRepository versions,
    IUnitOfWork unitOfWork,
    ILogger<CollectionService> logger) : ICollectionService
{
    public async Task<CollectionSummary> RunAsync(CollectionRunOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        List<SourceCollectionResult> results = [];
        foreach (INoteSourceScraper scraper in scrapers)
        {
            cancellationToken.ThrowIfCancellationRequested();

            SourceTally tally = new(scraper.SourceName);
            try
            {
                await RunSourceAsync(scraper, options, tally, cancellationToken);
            }
            catch (Exception exception) when (!IsCallerCancellation(exception, cancellationToken))
            {
                logger.LogError(exception, "Coleta da fonte {SourceName} falhou; as demais fontes seguem.", tally.SourceName);
                tally.Error = exception.Message;
            }

            results.Add(tally.ToResult());
        }

        return new CollectionSummary(results);
    }

    private async Task RunSourceAsync(INoteSourceScraper scraper, CollectionRunOptions options, SourceTally tally, CancellationToken cancellationToken)
    {
        IReadOnlyList<CollectedPublication> collected = await WithTimeoutAsync(
            scraper.CollectAsync,
            options.SourceTimeout,
            $"A fonte {tally.SourceName} não respondeu em {options.SourceTimeout}.",
            cancellationToken);
        tally.Collected = collected.Count;

        // Categoria vale por publicação (T-201); código desconhecido é registrado no log e a publicação é ignorada
        Dictionary<string, Category> knownCategories = new(StringComparer.Ordinal);
        List<CollectedPublication> accepted = [];
        foreach (IGrouping<string, CollectedPublication> group in collected.GroupBy(publication => NormalizeCode(publication.CategoryCode)))
        {
            Category? category = await categories.GetByCodeAsync(group.Key, cancellationToken);
            if (category is null)
            {
                int count = group.Count();
                tally.Skipped += count;
                logger.LogWarning(
                    "Fonte {SourceName}: categoria {CategoryCode} desconhecida; {Count} publicações ignoradas.",
                    tally.SourceName,
                    group.Key,
                    count);
                continue;
            }

            knownCategories[group.Key] = category;
            accepted.AddRange(group);
        }

        if (accepted.Count == 0)
        {
            return;
        }

        IReadOnlyList<KnownNoteVersion> known = await versions.ListKnownAsync(knownCategories.Keys.ToList(), cancellationToken);

        // NTs já gravadas (e as criadas nesta execução), para criar uma versão nova na NT certa
        Dictionary<(string CategoryCode, string Number), Guid> noteIds = [];
        foreach (KnownNoteVersion version in known)
        {
            noteIds.TryAdd(NoteKey(version.CategoryCode, version.Number), version.TechnicalNoteId);
        }

        // Classificação com o código normalizado, para casar com as versões conhecidas e com o dicionário de categorias
        IEnumerable<CollectedPublication> normalized = accepted.Select(publication =>
            publication with { CategoryCode = NormalizeCode(publication.CategoryCode) });

        foreach (PublicationClassification classification in VersionChangeDetector.Classify(normalized, known))
        {
            cancellationToken.ThrowIfCancellationRequested();

            CollectedPublication publication = classification.Publication;
            try
            {
                await ProcessAsync(classification, knownCategories[publication.CategoryCode], noteIds, options, tally, cancellationToken);
            }
            catch (Exception exception) when (!IsCallerCancellation(exception, cancellationToken))
            {
                tally.Failures++;
                logger.LogWarning(
                    exception,
                    "Fonte {SourceName}: falha ao processar a NT {Number} versão {Version}; segue para a próxima.",
                    tally.SourceName,
                    publication.Number,
                    publication.Version);
            }
        }
    }

    private async Task ProcessAsync(
        PublicationClassification classification,
        Category category,
        Dictionary<(string CategoryCode, string Number), Guid> noteIds,
        CollectionRunOptions options,
        SourceTally tally,
        CancellationToken cancellationToken)
    {
        CollectedPublication publication = classification.Publication;
        KnownNoteVersion? known = classification.Known;
        bool listingChanged = known is not null && (known.PdfUrl != publication.PdfUrl || known.PublishedOn != publication.PublishedOn);

        // Versão conhecida, com hash e sem mudança na listagem: só a varredura completa baixa o PDF de novo
        if (known is not null && known.Sha256 is not null && !listingChanged && !options.FullSweep)
        {
            tally.Unchanged++;
            return;
        }

        DownloadedPdf pdf = await WithTimeoutAsync(
            token => pdfDownloader.DownloadAsync(publication.PdfUrl, token),
            options.PdfTimeout,
            $"O PDF {publication.PdfUrl} não foi baixado em {options.PdfTimeout}.",
            cancellationToken);

        switch (VersionChangeDetector.Resolve(classification, pdf.Sha256))
        {
            case VersionChange.NewNote:
            case VersionChange.NewVersion:
                await RecordNewVersionAsync(publication, category, pdf.Sha256, noteIds, tally, cancellationToken);
                break;

            case VersionChange.HashRecorded:
            {
                NoteVersion version = await LoadVersionAsync(known!, cancellationToken);
                NoteVersion.EnsureValidPublication(publication.PublishedOn, publication.PdfUrl);
                version.SetPdfHash(pdf.Sha256);
                UpdateListing(version, publication, listingChanged);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                tally.HashRecorded++;
                break;
            }

            case VersionChange.Revised:
            {
                NoteVersion version = await LoadVersionAsync(known!, cancellationToken);
                NoteVersion.EnsureValidPublication(publication.PublishedOn, publication.PdfUrl);
                try
                {
                    version.Revise(pdf.Sha256);
                }
                catch (DomainException exception)
                {
                    // Análise em andamento: nada é alterado; o Worker vê Deferred no resumo e faz a varredura completa
                    // na próxima execução, que baixa o PDF de novo e refaz a revisão
                    tally.Deferred++;
                    logger.LogInformation(
                        "Fonte {SourceName}: revisão da NT {Number} versão {Version} adiada: {Reason}",
                        tally.SourceName,
                        publication.Number,
                        publication.Version,
                        exception.Message);
                    return;
                }

                UpdateListing(version, publication, listingChanged);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                tally.Revised++;
                logger.LogInformation(
                    "Fonte {SourceName}: PDF da NT {Number} versão {Version} republicado; marcada para reanálise.",
                    tally.SourceName,
                    publication.Number,
                    publication.Version);
                break;
            }

            case VersionChange.Unchanged:
                if (listingChanged)
                {
                    // Mesmo PDF com outra URL/data: guarda os valores novos para não baixar de novo na próxima execução
                    NoteVersion version = await LoadVersionAsync(known!, cancellationToken);
                    UpdateListing(version, publication, listingChanged);
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                }

                tally.Unchanged++;
                break;
        }
    }

    // NewNote e NewVersion seguem o mesmo caminho: se a NT ainda não existe (ou a 1ª versão dela falhou neste lote),
    // ela é criada junto com a versão. As entidades são validadas antes de qualquer Add, para nada ficar pendente
    private async Task RecordNewVersionAsync(
        CollectedPublication publication,
        Category category,
        string sha256,
        Dictionary<(string CategoryCode, string Number), Guid> noteIds,
        SourceTally tally,
        CancellationToken cancellationToken)
    {
        (string, string) key = NoteKey(category.Code, publication.Number);
        TechnicalNote? newNote = null;
        if (!noteIds.TryGetValue(key, out Guid noteId))
        {
            newNote = TechnicalNote.Create(publication.Number, publication.Title, category.Id);
            noteId = newNote.Id;
        }

        NoteVersion version = NoteVersion.Create(noteId, publication.Version, publication.PublishedOn, publication.PdfUrl, sha256);

        if (newNote is not null)
        {
            notes.Add(newNote);
        }

        versions.Add(version);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (newNote is not null)
        {
            noteIds[key] = noteId;
            tally.NewNotes++;
            logger.LogInformation("Fonte {SourceName}: NT nova {Number} versão {Version}.", tally.SourceName, publication.Number, version.Version);
        }
        else
        {
            tally.NewVersions++;
            logger.LogInformation("Fonte {SourceName}: versão nova {Version} da NT {Number}.", tally.SourceName, version.Version, publication.Number);
        }
    }

    private async Task<NoteVersion> LoadVersionAsync(KnownNoteVersion known, CancellationToken cancellationToken)
    {
        return await versions.GetByIdAsync(known.NoteVersionId, cancellationToken)
            ?? throw new NotFoundException($"Versão {known.NoteVersionId} não encontrada.");
    }

    private static void UpdateListing(NoteVersion version, CollectedPublication publication, bool listingChanged)
    {
        if (listingChanged)
        {
            version.UpdatePublication(publication.PublishedOn, publication.PdfUrl);
        }
    }

    // Executa com um timeout próprio, ligado ao token do chamador; o estouro do timeout vira TimeoutException
    // (falha isolada da fonte ou da publicação), enquanto o cancelamento do chamador segue como cancelamento
    private static async Task<T> WithTimeoutAsync<T>(
        Func<CancellationToken, Task<T>> action,
        TimeSpan timeout,
        string timeoutMessage,
        CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        try
        {
            return await action(timeoutSource.Token);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested && timeoutSource.IsCancellationRequested)
        {
            throw new TimeoutException(timeoutMessage, exception);
        }
    }

    private static bool IsCallerCancellation(Exception exception, CancellationToken cancellationToken)
    {
        return exception is OperationCanceledException && cancellationToken.IsCancellationRequested;
    }

    private static string NormalizeCode(string categoryCode)
    {
        return categoryCode.Trim().ToUpperInvariant();
    }

    // Mesma regra do detector: categoria e número sem diferenciar maiúsculas
    private static (string CategoryCode, string Number) NoteKey(string categoryCode, string number)
    {
        return (NormalizeCode(categoryCode), number.ToUpperInvariant());
    }

    // Contadores de uma fonte, montados durante a execução
    private sealed class SourceTally(string sourceName)
    {
        public string SourceName { get; } = sourceName;

        public int Collected { get; set; }

        public int NewNotes { get; set; }

        public int NewVersions { get; set; }

        public int Revised { get; set; }

        public int HashRecorded { get; set; }

        public int Unchanged { get; set; }

        public int Skipped { get; set; }

        public int Deferred { get; set; }

        public int Failures { get; set; }

        public string? Error { get; set; }

        public SourceCollectionResult ToResult()
        {
            return new SourceCollectionResult(SourceName, Collected, NewNotes, NewVersions, Revised, HashRecorded, Unchanged, Skipped, Deferred, Failures, Error);
        }
    }
}
