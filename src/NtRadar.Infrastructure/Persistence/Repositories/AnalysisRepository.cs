using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;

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
}
