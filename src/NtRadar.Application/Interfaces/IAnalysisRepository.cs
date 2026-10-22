using NtRadar.Domain.Entities;

namespace NtRadar.Application.Interfaces;

// Análises por IA (T-303); Add só marca para gravar (IUnitOfWork.SaveChangesAsync grava)
// Uma versão pode ter várias análises (reanálises): nada é sobrescrito, a mais recente é a vigente
public interface IAnalysisRepository
{
    void Add(Analysis analysis);

    // Análise vigente da versão (maior GeneratedAt), ou null sem análise. Rastreada: a revisão humana (T-304) altera o
    // conteúdo (Analysis.ReviseContent) e grava pelo IUnitOfWork
    Task<Analysis?> GetLatestByVersionAsync(Guid noteVersionId, CancellationToken cancellationToken = default);
}
