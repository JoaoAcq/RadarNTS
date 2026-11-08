using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NtRadar.Application.Features.Collection;
using NtRadar.Infrastructure.Scrapers.Common;

namespace NtRadar.Infrastructure.Scrapers.Cte;

// Scraper do portal CT-e: baixa a listagem de Notas Técnicas e delega a interpretação ao parser.
// Isolado das demais fontes; falhas (HTTP ou página sem a listagem) são sinalizadas por exceção.
public sealed class CtePortalScraper(HttpClient httpClient, IOptions<CtePortalOptions> options, ILogger<CtePortalScraper> logger) : INoteSourceScraper
{
    public static readonly Uri BaseUri = DfeSharedPortal.BaseUri;

    public static readonly Uri ListingUrl = DfeSharedPortal.ListingUrl;

    public string SourceName => "cte-portal";

    public string CategoryCode => CtePortalListingParser.CategoryCode;

    // Mesmo portal ASP.NET do NF-e: exige cookies para não entrar em laço de redirecionamentos
    public static HttpClientHandler CreatePrimaryHandler()
    {
        return PortalHtml.CreatePrimaryHandler();
    }

    public async Task<IReadOnlyList<CollectedPublication>> CollectAsync(CancellationToken cancellationToken)
    {
        var collection = await FetchListingAsync(cancellationToken);
        if (collection.SkippedCount > 0)
        {
            logger.LogWarning(
                "Scraper {SourceName}: {SkippedCount} de {EntryCount} itens da listagem foram descartados por não poderem ser interpretados.",
                SourceName,
                collection.SkippedCount,
                collection.EntryCount);
        }

        return collection.Publications;
    }

    // Para a limpeza do banco: BP-e/MDF-e (excluídos de propósito) e duplicatas não contam como descartados
    public async Task<ListingCollection> CollectForMaintenanceAsync(CancellationToken cancellationToken)
    {
        var collection = await FetchListingAsync(cancellationToken);

        // Itens sem pista de tipo podem ser deste DF-e: a listagem é parcial, então a limpeza deve pular a categoria
        return collection.AmbiguousCount > 0
            ? new ListingCollection(collection.Publications, collection.EntryCount, collection.SkippedCount + collection.AmbiguousCount)
            : new ListingCollection(collection.Publications, collection.EntryCount, collection.SkippedCount);
    }

    private async Task<DfeListing> FetchListingAsync(CancellationToken cancellationToken)
    {
        using var response = await httpClient.GetAsync(ListingUrl, cancellationToken);
        response.EnsureSuccessStatusCode();

        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        var html = PortalHtml.Decode(bytes, response.Content.Headers.ContentType?.CharSet);

        var listing = CtePortalListingParser.ParseListing(
            html,
            BaseUri,
            options.Value.MinimumYear,
            title => logger.LogWarning("Scraper {SourceName}: item sem indicação de tipo (CT-e/MDF-e/BP-e) no título nem na descrição: {Title}.", SourceName, title));
        if (!listing.HasListingContainer && listing.EntryCount == 0)
        {
            throw new InvalidDataException($"A página de {ListingUrl} não contém a listagem de Notas Técnicas esperada.");
        }

        if (listing.Publications.Count == 0 && listing.SkippedCount > 0)
        {
            // Nenhum CT-e interpretado e há itens ilegíveis: o formato dos títulos mudou
            throw new InvalidDataException($"Nenhum dos {listing.SkippedCount} itens candidatos da listagem de {ListingUrl} pôde ser interpretado.");
        }

        return listing;
    }
}
