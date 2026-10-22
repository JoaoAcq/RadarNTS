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
}
