namespace NtRadar.Application.Features.Collection;

// Situação da coleta (T-407): o Worker registra cada execução e a barra superior lê a última
public interface ICollectionStatusService
{
    Task RecordRunAsync(CollectionRunRecord run, CancellationToken cancellationToken = default);

    Task<CollectionStatusDto> GetCollectionStatusAsync(CancellationToken cancellationToken = default);
}
