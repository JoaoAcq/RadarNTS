using Microsoft.Extensions.Logging;
using NtRadar.Application.Features.Collection;
using NtRadar.Application.Interfaces;

namespace NtRadar.Application.Features.Maintenance;

// Manutenção (T-206): apaga do banco as NTs que não estão mais na listagem vigente do portal.
//
// Por scraper: coleta a lista vigente -> compara com as NTs gravadas da categoria -> candidatas = número fora da lista
// e que não começa com "EX " (exemplos de desenvolvimento). Nunca apaga com base em listagem falha, vazia ou parcial
// (itens não interpretados): a categoria inteira é ignorada. Também ignora a categoria quando há mais candidatas que o
// limite (MaxDeletions) ou quando alguma tem dados de usuários (acompanhamentos/anotações) sem Force.
// Cada NT é apagada em ordem segura para as chaves estrangeiras (anotações, acompanhamentos, marcos, análises,
// versões, NT) e num único SaveChanges; sem Force, dados de usuários vistos só na carga para remoção também a poupam; a falha de uma NT não interrompe as demais.
public sealed class NonCurrentNotesCleanupService(
    IEnumerable<INoteSourceScraper> scrapers,
    INoteCleanupRepository cleanup,
    IUnitOfWork unitOfWork,
    ILogger<NonCurrentNotesCleanupService> logger)
{
    // Prefixo dos exemplos de desenvolvimento (seed), sempre preservados
    public const string ExamplePrefix = "EX ";

    public async Task<NonCurrentNotesCleanupSummary> RunAsync(
        bool dryRun,
        NonCurrentNotesCleanupOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new NonCurrentNotesCleanupOptions();
        List<CategoryCleanupResult> results = [];
        foreach (INoteSourceScraper scraper in scrapers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            results.Add(await CleanCategoryAsync(scraper, dryRun, options, cancellationToken));
        }

        NonCurrentNotesCleanupSummary summary = new(dryRun, results);
        logger.LogInformation(
            "Limpeza de NTs não vigentes concluída (dry run: {DryRun}): {Candidates} candidatas, {Deleted} apagadas.",
            dryRun,
            summary.TotalCandidates,
            summary.TotalDeleted);
        return summary;
    }

    private async Task<CategoryCleanupResult> CleanCategoryAsync(
        INoteSourceScraper scraper,
        bool dryRun,
        NonCurrentNotesCleanupOptions options,
        CancellationToken cancellationToken)
    {
        string categoryCode = scraper.CategoryCode.Trim().ToUpperInvariant();

        HashSet<string> current;
        try
        {
            ListingCollection listing = await scraper.CollectForMaintenanceAsync(cancellationToken);
            if (listing.SkippedCount > 0)
            {
                logger.LogWarning(
                    "Fonte {SourceName}: listagem parcial ({SkippedCount} de {EntryCount} itens não interpretados); categoria {CategoryCode} ignorada, nada será apagado.",
                    scraper.SourceName,
                    listing.SkippedCount,
                    listing.EntryCount,
                    categoryCode);
                return Skip(scraper, categoryCode, $"listagem parcial: {listing.SkippedCount} itens não interpretados");
            }

            current = listing.Publications
                .Where(publication => string.Equals(publication.CategoryCode, categoryCode, StringComparison.OrdinalIgnoreCase))
                .Select(publication => publication.Number)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Fonte {SourceName}: coleta falhou; categoria {CategoryCode} ignorada, nada será apagado.", scraper.SourceName, categoryCode);
            return Skip(scraper, categoryCode, $"coleta falhou: {exception.Message}");
        }

        if (current.Count == 0)
        {
            logger.LogWarning("Fonte {SourceName}: listagem vazia; categoria {CategoryCode} ignorada, nada será apagado.", scraper.SourceName, categoryCode);
            return Skip(scraper, categoryCode, "listagem vazia");
        }

        IReadOnlyList<StoredNote> stored = await cleanup.ListNotesAsync(categoryCode, cancellationToken);
        List<StoredNote> candidates = stored
            .Where(note => !current.Contains(note.Number)
                && !note.Number.StartsWith(ExamplePrefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(note => note.Number, StringComparer.Ordinal)
            .ToList();

        logger.LogInformation(
            "Categoria {CategoryCode}: {CurrentCount} NTs vigentes no portal, {StoredCount} gravadas, {CandidateCount} não vigentes.",
            categoryCode,
            current.Count,
            stored.Count,
            candidates.Count);

        List<string> candidateNumbers = candidates.Select(note => note.Number).ToList();

        if (candidates.Count > options.MaxDeletions)
        {
            string reason = $"{candidates.Count} candidatas excedem o limite de {options.MaxDeletions} (use --max-deletions)";
            logger.LogWarning("Categoria {CategoryCode} ignorada, nada será apagado: {Reason}.", categoryCode, reason);
            return Skip(scraper, categoryCode, reason, current.Count, candidateNumbers);
        }

        List<StoredNote> withUserData = candidates.Where(note => note.TrackingCount > 0 || note.AnnotationCount > 0).ToList();
        if (withUserData.Count > 0 && !options.Force)
        {
            string reason = $"NTs com acompanhamentos ou anotações de usuários ({string.Join(", ", withUserData.Select(note => note.Number))}); use --force para apagar";
            logger.LogWarning("Categoria {CategoryCode} ignorada, nada será apagado: {Reason}.", categoryCode, reason);
            return Skip(scraper, categoryCode, reason, current.Count, candidateNumbers);
        }

        int deleted = 0;
        int failed = 0;
        List<string> skippedNotes = [];
        foreach (StoredNote candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (dryRun)
            {
                logger.LogInformation("Dry run: a NT {Number} ({Title}) seria apagada.", candidate.Number, candidate.Title);
                continue;
            }

            try
            {
                switch (await DeleteNoteAsync(candidate, options.Force, cancellationToken))
                {
                    case DeleteOutcome.Deleted:
                        deleted++;
                        logger.LogInformation("NT {Number} ({Title}) apagada.", candidate.Number, candidate.Title);
                        break;
                    case DeleteOutcome.UserData:
                        skippedNotes.Add($"{candidate.Number}: dados de usuários surgiram depois da listagem; use --force para apagar");
                        logger.LogWarning("NT {Number} ignorada: tem acompanhamentos ou anotações de usuários (sem --force).", candidate.Number);
                        break;
                }
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                failed++;
                logger.LogError(exception, "Falha ao apagar a NT {Number}; as demais seguem.", candidate.Number);
            }
        }

        return new CategoryCleanupResult(
            categoryCode,
            scraper.SourceName,
            current.Count,
            candidateNumbers,
            deleted,
            failed,
            null,
            skippedNotes);
    }

    // Ordem segura para as FKs: anotações -> acompanhamentos -> marcos -> análises -> versões -> NT
    private async Task<DeleteOutcome> DeleteNoteAsync(StoredNote candidate, bool force, CancellationToken cancellationToken)
    {
        NoteDeletion? deletion = await cleanup.LoadForDeletionAsync(candidate.Id, cancellationToken);
        if (deletion is null)
        {
            return DeleteOutcome.Missing;
        }

        // Reconfere com a carga rastreada: acompanhamentos/anotações podem ter surgido depois da listagem
        if (!force && (deletion.Trackings.Count > 0 || deletion.Annotations.Count > 0))
        {
            return DeleteOutcome.UserData;
        }

        foreach (var annotation in deletion.Annotations)
        {
            cleanup.Remove(annotation);
        }

        foreach (var tracking in deletion.Trackings)
        {
            cleanup.Remove(tracking);
        }

        foreach (var milestone in deletion.Milestones)
        {
            cleanup.Remove(milestone);
        }

        foreach (var analysis in deletion.Analyses)
        {
            cleanup.Remove(analysis);
        }

        foreach (var version in deletion.Versions)
        {
            cleanup.Remove(version);
        }

        cleanup.Remove(deletion.Note);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return DeleteOutcome.Deleted;
    }

    private enum DeleteOutcome
    {
        Deleted,
        Missing,
        UserData,
    }

    private static CategoryCleanupResult Skip(
        INoteSourceScraper scraper,
        string categoryCode,
        string reason,
        int currentCount = 0,
        IReadOnlyList<string>? candidates = null)
    {
        return new CategoryCleanupResult(categoryCode, scraper.SourceName, currentCount, candidates ?? [], 0, 0, reason);
    }
}
