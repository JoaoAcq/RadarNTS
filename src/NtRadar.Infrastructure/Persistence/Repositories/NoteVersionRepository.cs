using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Features.Analysis;
using NtRadar.Application.Features.Collection;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Infrastructure.Persistence.Repositories;

public sealed class NoteVersionRepository(NtRadarDbContext context) : INoteVersionRepository
{
    public Task<NoteVersion?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return context.NoteVersions.SingleOrDefaultAsync(version => version.Id == id, cancellationToken);
    }

    // Só leitura (checagem de versão repetida e Cronograma): sem rastreamento
    public async Task<IReadOnlyList<NoteVersion>> ListByNoteAsync(Guid technicalNoteId, CancellationToken cancellationToken = default)
    {
        return await context.NoteVersions
            .AsNoTracking()
            .Where(version => version.TechnicalNoteId == technicalNoteId)
            .ToListAsync(cancellationToken);
    }

    // Coletor (T-205): versões gravadas das categorias pedidas, sem rastreamento; o Contains vira "= ANY(@codes)"
    // Os códigos chegam em maiúsculas, como Category grava
    public async Task<IReadOnlyList<KnownNoteVersion>> ListKnownAsync(IReadOnlyCollection<string> categoryCodes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(categoryCodes);

        if (categoryCodes.Count == 0)
        {
            return [];
        }

        return await (
                from version in context.NoteVersions.AsNoTracking()
                join note in context.TechnicalNotes.AsNoTracking() on version.TechnicalNoteId equals note.Id
                join category in context.Categories.AsNoTracking() on note.CategoryId equals category.Id
                where categoryCodes.Contains(category.Code)
                select new KnownNoteVersion(
                    category.Code,
                    note.Number,
                    version.Version,
                    version.PdfSha256,
                    version.PdfUrl,
                    version.PublishedOn,
                    note.Id,
                    version.Id))
            .ToListAsync(cancellationToken);
    }

    // T-702: versão gravada da categoria com o mesmo hash de PDF (índice em pdf_sha256); a mais antiga primeiro, Id como desempate
    public async Task<KnownNoteVersion?> FindByHashAsync(string categoryCode, string sha256, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(categoryCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(sha256);

        string hash = sha256.ToLowerInvariant();
        return await (
                from version in context.NoteVersions.AsNoTracking()
                join note in context.TechnicalNotes.AsNoTracking() on version.TechnicalNoteId equals note.Id
                join category in context.Categories.AsNoTracking() on note.CategoryId equals category.Id
                where category.Code == categoryCode && version.PdfSha256 == hash
                orderby version.PublishedOn, version.Id
                select new KnownNoteVersion(
                    category.Code,
                    note.Number,
                    version.Version,
                    version.PdfSha256,
                    version.PdfUrl,
                    version.PublishedOn,
                    note.Id,
                    version.Id))
            .FirstOrDefaultAsync(cancellationToken);
    }

    // Análise (T-303): retrato das versões Pending com a identificação da NT, menos tentativas primeiro (uma versão que
    // falha de forma transitória não trava a fila), depois as publicadas mais recentemente (Id como desempate estável); sem rastreamento, a análise recarrega cada versão por GetByIdAsync
    public async Task<IReadOnlyList<PendingAnalysis>> ListPendingAnalysisAsync(int limit, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        return await (
                from version in context.NoteVersions.AsNoTracking()
                join note in context.TechnicalNotes.AsNoTracking() on version.TechnicalNoteId equals note.Id
                join category in context.Categories.AsNoTracking() on note.CategoryId equals category.Id
                where version.AnalysisStatus == AnalysisStatus.Pending
                orderby version.AnalysisAttempts, version.PublishedOn descending, version.Id
                select new PendingAnalysis(version.Id, category.Code, note.Number, note.Title, version.Version, version.PdfUrl))
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    // Análises presas: InProgress iniciadas antes do limite (ou sem início gravado, ex.: linhas anteriores à T-303)
    // Rastreadas: a análise as devolve a Pending e o SaveChanges grava
    public async Task<IReadOnlyList<NoteVersion>> ListStuckAnalysisAsync(DateTimeOffset startedBefore, CancellationToken cancellationToken = default)
    {
        return await context.NoteVersions
            .Where(version => version.AnalysisStatus == AnalysisStatus.InProgress
                && (version.AnalysisStartedAt == null || version.AnalysisStartedAt < startedBefore))
            .ToListAsync(cancellationToken);
    }

    public void Add(NoteVersion version)
    {
        context.NoteVersions.Add(version);
    }
}
