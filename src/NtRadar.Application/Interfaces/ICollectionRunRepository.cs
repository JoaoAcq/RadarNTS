using NtRadar.Application.Features.Collection;

namespace NtRadar.Application.Interfaces;

// Execuções da coleta (T-407); Add só marca para gravar (IUnitOfWork.SaveChangesAsync grava). Todas as execuções
// ficam gravadas (poucas por dia); as leituras são sem rastreamento
public interface ICollectionRunRepository
{
    void Add(CollectionRunRecord run);

    // Execução terminada por último (maior FinishedAt), ou null se nunca houve
    Task<CollectionRunRecord?> GetLatestAsync(CancellationToken cancellationToken = default);

    // FinishedAt da última execução com resultado Succeeded, ou null
    Task<DateTimeOffset?> GetLastSucceededAtAsync(CancellationToken cancellationToken = default);
}
