namespace NtRadar.Web.Presentation;

// Fonte do status da coleta para o indicador da barra superior.
// A implementação padrão devolve "desconhecido"; a ligação com a consulta GetCollectionStatus da Application vem depois.
public interface ICollectionStatusSource
{
    Task<CollectionStatusView> GetAsync(CancellationToken cancellationToken = default);
}
