namespace NtRadar.Application.Features.Collection;

// Contrato de um scraper de portal fiscal; um scraper por fonte, isolado dos demais
public interface INoteSourceScraper
{
    // Nome da fonte, usado em logs e no isolamento de falhas
    string SourceName { get; }

    // Código da categoria coberta (ex.: "NFE"), resolvido contra a entidade Category
    string CategoryCode { get; }

    // Lê a listagem do portal e devolve as publicações encontradas.
    // Devolve lista vazia (nunca null) quando a listagem não tem itens.
    // Sinaliza falha (portal inacessível, HTML que não pode ser interpretado) lançando exceção,
    // para que o Worker isole cada scraper (T-205).
    Task<IReadOnlyList<CollectedPublication>> CollectAsync(CancellationToken cancellationToken);
}
