using Microsoft.Extensions.Logging;
using NtRadar.Application.Common;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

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
// T-702: NT/versão nova cujo PDF tem o mesmo SHA-256 de uma versão já gravada da categoria (ou criada antes no mesmo
// lote) não é gravada: é a mesma publicação com número/versão escritos de outro jeito. Conta em DuplicateByHash e o log
// diz com qual versão gravada casou; no lote, vale a primeira.
// Limite conhecido: a publicação ignorada não é gravada, então o PDF é baixado de novo a cada varredura completa (o log
// fica em Debug depois da contagem, para não repetir o aviso a cada execução).
//
// Revisão adiada (análise em andamento) e, T-305, qualquer gravação de versão conhecida recusada por alteração concorrente
// (token xmin) contam em Deferred: o Worker força a varredura completa na próxima execução.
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

        // Hashes já gravados/criados neste lote por categoria (T-702): o segundo PDF idêntico não é gravado
        HashSet<(string CategoryCode, string Sha256)> batchHashes = [];

        // Classificação com o código normalizado, para casar com as versões conhecidas e com o dicionário de categorias
        IEnumerable<CollectedPublication> normalized = accepted.Select(publication =>
            publication with { CategoryCode = NormalizeCode(publication.CategoryCode) });

        foreach (PublicationClassification classification in VersionChangeDetector.Classify(normalized, known))
        {
            cancellationToken.ThrowIfCancellationRequested();

            CollectedPublication publication = classification.Publication;
            try
            {
                await ProcessAsync(classification, knownCategories[publication.CategoryCode], noteIds, batchHashes, options, tally, cancellationToken);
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
        HashSet<(string CategoryCode, string Sha256)> batchHashes,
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
                await RecordNewVersionAsync(publication, category, pdf.Sha256, noteIds, batchHashes, tally, cancellationToken);
                break;

            case VersionChange.HashRecorded:
            {
                NoteVersion version = await LoadVersionAsync(known!, cancellationToken);
                NoteVersion.EnsureValidPublication(publication.PublishedOn, publication.PdfUrl);
                version.SetPdfHash(pdf.Sha256);
                UpdateListing(version, publication, listingChanged);
                if (!await SaveKnownVersionAsync(publication, tally, cancellationToken))
                {
                    return;
                }

                tally.HashRecorded++;
                break;
            }

            case VersionChange.Revised:
            {
                NoteVersion version = await LoadVersionAsync(known!, cancellationToken);
                NoteVersion.EnsureValidPublication(publication.PublishedOn, publication.PdfUrl);

                // Conferido explicitamente (e não pela DomainException do Revise, que também cobre outros erros):
                // análise em andamento adia a revisão sem alterar nada; o Worker vê Deferred no resumo e faz a
                // varredura completa na próxima execução, que baixa o PDF de novo e refaz a revisão. Uma análise presa
                // em InProgress (processo caiu) é devolvida a Pending pela própria análise (T-303, Analyzer:StuckAfter)
                if (version.AnalysisStatus == AnalysisStatus.InProgress)
                {
                    tally.Deferred++;
                    logger.LogInformation(
                        "Fonte {SourceName}: revisão da NT {Number} versão {Version} adiada: análise em andamento.",
                        tally.SourceName,
                        publication.Number,
                        publication.Version);
                    return;
                }

                version.Revise(pdf.Sha256);
                UpdateListing(version, publication, listingChanged);
                if (!await SaveKnownVersionAsync(publication, tally, cancellationToken))
                {
                    return;
                }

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
                    if (!await SaveKnownVersionAsync(publication, tally, cancellationToken))
                    {
                        return;
                    }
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
        HashSet<(string CategoryCode, string Sha256)> batchHashes,
        SourceTally tally,
        CancellationToken cancellationToken)
    {
        // T-702: mesmo PDF já gravado na categoria (ou criado antes neste lote) = mesma versão; não cria nada
        string hash = sha256.ToLowerInvariant();
        (string, string) hashKey = (NormalizeCode(category.Code), hash);
        KnownNoteVersion? sameHash = batchHashes.Contains(hashKey)
            ? null
            : await versions.FindByHashAsync(hashKey.Item1, hash, cancellationToken);
        if (sameHash is not null || batchHashes.Contains(hashKey))
        {
            tally.DuplicateByHash++;
            if (sameHash is not null)
            {
                logger.LogDebug(
                    "Fonte {SourceName}: NT {Number} versão {Version} ignorada: o PDF é idêntico ao da NT {MatchNumber} versão {MatchVersion} já gravada.",
                    tally.SourceName,
                    publication.Number,
                    publication.Version,
                    sameHash.Number,
                    sameHash.Version);
            }
            else
            {
                logger.LogDebug(
                    "Fonte {SourceName}: NT {Number} versão {Version} ignorada: o PDF é idêntico ao de outra publicação deste lote.",
                    tally.SourceName,
                    publication.Number,
                    publication.Version);
            }

            return;
        }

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
        batchHashes.Add(hashKey);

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

    // Grava a alteração de uma versão já conhecida (hash, revisão, URL/data). T-305: se a análise ou a revisão humana
    // gravou a versão entre a leitura e esta gravação (token xmin), a alteração é adiada como a da análise em andamento:
    // conta em Deferred e o Worker força a varredura completa, que baixa o PDF de novo e refaz a gravação.
    // Devolve false quando adiou
    private async Task<bool> SaveKnownVersionAsync(CollectedPublication publication, SourceTally tally, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (ConflictException exception) when (exception.Reason == ConflictReason.ConcurrentChange)
        {
            tally.Deferred++;
            logger.LogInformation(
                exception,
                "Fonte {SourceName}: gravação da NT {Number} versão {Version} adiada: a versão foi alterada por outra operação.",
                tally.SourceName,
                publication.Number,
                publication.Version);
            return false;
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

    // Timeout próprio (fonte ou PDF); o estouro vira TimeoutException, o cancelamento do chamador segue como cancelamento
    private static Task<T> WithTimeoutAsync<T>(
        Func<CancellationToken, Task<T>> action,
        TimeSpan timeout,
        string timeoutMessage,
        CancellationToken cancellationToken)
    {
        return OperationTimeout.RunAsync(action, timeout, timeoutMessage, cancellationToken);
    }

    private static bool IsCallerCancellation(Exception exception, CancellationToken cancellationToken)
    {
        return OperationTimeout.IsCallerCancellation(exception, cancellationToken);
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

        public int DuplicateByHash { get; set; }

        public string? Error { get; set; }

        public SourceCollectionResult ToResult()
        {
            return new SourceCollectionResult(SourceName, Collected, NewNotes, NewVersions, Revised, HashRecorded, Unchanged, Skipped, Deferred, Failures, Error, DuplicateByHash);
        }
    }
}
