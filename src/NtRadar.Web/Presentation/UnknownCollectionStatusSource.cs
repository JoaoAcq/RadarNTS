namespace NtRadar.Web.Presentation;

// Implementação provisória: ainda não há consulta do status da coleta, então o indicador fica neutro
public sealed class UnknownCollectionStatusSource : ICollectionStatusSource
{
    public Task<CollectionStatusView> GetAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(CollectionStatusView.Unknown);
}
