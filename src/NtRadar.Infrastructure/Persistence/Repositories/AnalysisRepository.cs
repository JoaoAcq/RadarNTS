using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Infrastructure.Persistence.Repositories;

// Análises por IA (T-303); o conteúdo vai para a coluna jsonb (AnalysisConfiguration)
public sealed class AnalysisRepository(NtRadarDbContext context) : IAnalysisRepository
{
    public void Add(Analysis analysis)
    {
        context.Analyses.Add(analysis);
    }

    // Rastreada: a revisão humana (T-304, Analysis.ReviseContent) é gravada pelo SaveChanges da unidade de trabalho.
    // Empate de GeneratedAt (improvável: uma análise por execução) desempatado pelo Id, para o resultado ser estável
    public Task<Analysis?> GetLatestByVersionAsync(Guid noteVersionId, CancellationToken cancellationToken = default)
    {
        return context.Analyses
            .Where(analysis => analysis.NoteVersionId == noteVersionId)
            .OrderByDescending(analysis => analysis.GeneratedAt)
            .ThenByDescending(analysis => analysis.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<Analysis?> FindLatestForSamePdfAsync(string pdfSha256, Guid excludingNoteVersionId, CancellationToken cancellationToken = default)
    {
        return (
                from analysis in context.Analyses.AsNoTracking()
                join version in context.NoteVersions.AsNoTracking() on analysis.NoteVersionId equals version.Id
                where version.PdfSha256 == pdfSha256
                      && version.Id != excludingNoteVersionId
                      && version.AnalysisStatus == AnalysisStatus.Completed
                orderby analysis.GeneratedAt descending, analysis.Id descending
                select analysis)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
