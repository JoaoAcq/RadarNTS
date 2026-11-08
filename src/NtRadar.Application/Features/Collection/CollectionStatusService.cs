using NtRadar.Application.Interfaces;

namespace NtRadar.Application.Features.Collection;

// Situação da coleta (T-407): o Worker grava cada execução (RecordRunAsync, num escopo próprio) e a barra superior
// (CollectionStatus, T-401) lê a última execução e o último sucesso
public sealed class CollectionStatusService(ICollectionRunRepository runs, IUnitOfWork unitOfWork) : ICollectionStatusService
{
    public async Task RecordRunAsync(CollectionRunRecord run, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);

        runs.Add(run);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<CollectionStatusDto> GetCollectionStatusAsync(CancellationToken cancellationToken = default)
    {
        CollectionRunRecord? lastRun = await runs.GetLatestAsync(cancellationToken);
        if (lastRun is null)
        {
            return new CollectionStatusDto(null, null);
        }

        DateTimeOffset? lastSucceededAt = lastRun.Outcome == CollectionRunOutcome.Succeeded
            ? lastRun.FinishedAt
            : await runs.GetLastSucceededAtAsync(cancellationToken);

        return new CollectionStatusDto(lastRun, lastSucceededAt);
    }
}
