namespace NtRadar.Application.Features.Collection;

// Caso de uso da coleta (T-205): executa todos os scrapers e grava as NTs/versões novas
// Abstração para o Worker poder ser testado sem a persistência
public interface ICollectionService
{
    // Falhas de uma fonte ou de uma publicação ficam no resumo; só o cancelamento do chamador é propagado
    Task<CollectionSummary> RunAsync(CollectionRunOptions options, CancellationToken cancellationToken = default);
}
