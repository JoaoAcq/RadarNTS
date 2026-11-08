using Microsoft.Extensions.Logging;
using NtRadar.Application.Features.Collection;
using NtRadar.Application.Interfaces;

namespace NtRadar.Application.Features.Maintenance;

// Manutenção (T-206): apaga do banco as NTs que não estão mais na listagem vigente do portal.
//
// Por scraper: coleta a lista vigente -> compara com as NTs gravadas da categoria -> candidatas = número fora da lista
// e que não começa com "EX " (exemplos de desenvolvimento). Nunca apaga com base em listagem falha ou vazia: a categoria
// inteira é ignorada. Cada NT é apagada em ordem segura para as chaves estrangeiras (anotações, acompanhamentos, marcos,
// análises, versões, NT) e num único SaveChanges; a falha de uma NT não interrompe as demais.
public sealed class NonCurrentNotesCleanupService(
    IEnumerable<INoteSourceScraper> scrapers,
    INoteCleanupRepository cleanup,
    IUnitOfWork unitOfWork,
    ILogger<NonCurrentNotesCleanupService> logger)
{
    // Prefixo dos exemplos de desenvolvimento (seed), sempre preservados
    public const string ExamplePrefix = "EX ";

    public async Task<NonCurrentNotesCleanupSummary> RunAsync(bool dryRun, CancellationToken cancellationToken = default)
    {
        List<CategoryCleanupResult> results = [];
        foreach (INoteSourceScraper scraper in scrapers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            results.Add(await CleanCategoryAsync(scraper, dryRun, cancellationToken));
        }

        NonCurrentNotesCleanupSummary summary = new(dryRun, results);
        logger.LogInformation(
            "Limpeza de NTs não vigentes concluída (dry run: {DryRun}): {Candidates} candidatas, {Deleted} apagadas.",
            dryRun,
            summary.TotalCandidates,
            summary.TotalDeleted);
        return summary;
    }

    private async Task<CategoryCleanupResult> CleanCategoryAsync(INoteSourceScraper scraper, bool dryRun, CancellationToken cancellationToken)
    {
        string categoryCode = scraper.CategoryCode.Trim().ToUpperInvariant();

        HashSet<string> current;
        try
        {
            IReadOnlyList<CollectedPublication> publications = await scraper.CollectAsync(cancellationToken);
            current = publications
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

        int deleted = 0;
        int failed = 0;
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
                if (await DeleteNoteAsync(candidate, cancellationToken))
                {
                    deleted++;
                    logger.LogInformation("NT {Number} ({Title}) apagada.", candidate.Number, candidate.Title);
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
            candidates.Select(note => note.Number).ToList(),
            deleted,
            failed,
            null);
    }

    // Ordem segura para as FKs: anotações -> acompanhamentos -> marcos -> análises -> versões -> NT
    private async Task<bool> DeleteNoteAsync(StoredNote candidate, CancellationToken cancellationToken)
    {
        NoteDeletion? deletion = await cleanup.LoadForDeletionAsync(candidate.Id, cancellationToken);
        if (deletion is null)
        {
            return false;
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
        return true;
    }

    private static CategoryCleanupResult Skip(INoteSourceScraper scraper, string categoryCode, string reason)
    {
        return new CategoryCleanupResult(categoryCode, scraper.SourceName, 0, [], 0, 0, reason);
    }
}
