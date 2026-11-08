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

    // Coleta para manutenção destrutiva (T-206): além das publicações, informa quantos itens a listagem tinha e
    // quantos não puderam ser interpretados. Quem apaga dados com base na listagem só pode confiar nela quando
    // SkippedCount for zero. Mesmas regras de falha de CollectAsync.
    Task<ListingCollection> CollectForMaintenanceAsync(CancellationToken cancellationToken);
}

// Resultado da coleta para manutenção: EntryCount = itens encontrados na listagem; SkippedCount = itens descartados
// por não poderem ser interpretados (listagem parcial quando maior que zero)
public sealed record ListingCollection(IReadOnlyList<CollectedPublication> Publications, int EntryCount, int SkippedCount);
