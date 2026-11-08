using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NtRadar.Application.Features.Collection;
using NtRadar.Infrastructure.Scrapers.Common;

namespace NtRadar.Infrastructure.Scrapers.Mdfe;

// Scraper das NTs do MDF-e (listagem do portal CT-e): baixa a listagem de Notas Técnicas e delega a interpretação ao parser.
// Isolado das demais fontes; falhas (HTTP ou página sem a listagem) são sinalizadas por exceção.
public sealed class MdfePortalScraper(HttpClient httpClient, IOptions<MdfePortalOptions> options, ILogger<MdfePortalScraper> logger) : INoteSourceScraper
{
    public static readonly Uri BaseUri = Cte.CtePortalScraper.BaseUri;

    // Mesma página do CT-e: é a única listagem estática com data de publicação das NTs do MDF-e
    public static readonly Uri ListingUrl = Cte.CtePortalScraper.ListingUrl;

    public string SourceName => "mdfe-portal";

    public string CategoryCode => MdfePortalListingParser.CategoryCode;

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

    // Para a limpeza do banco: CT-e/BP-e (excluídos de propósito) e duplicatas não contam como descartados
    public Task<ListingCollection> CollectForMaintenanceAsync(CancellationToken cancellationToken)
    {
        return FetchListingAsync(cancellationToken);
    }

    private async Task<ListingCollection> FetchListingAsync(CancellationToken cancellationToken)
    {
        using var response = await httpClient.GetAsync(ListingUrl, cancellationToken);
        response.EnsureSuccessStatusCode();

        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        var html = PortalHtml.Decode(bytes, response.Content.Headers.ContentType?.CharSet);

        var listing = MdfePortalListingParser.ParseListing(html, BaseUri, options.Value.MinimumYear);
        if (!listing.HasListingContainer && listing.EntryCount == 0)
        {
            throw new InvalidDataException($"A página de {ListingUrl} não contém a listagem de Notas Técnicas esperada.");
        }

        if (listing.Publications.Count == 0 && listing.SkippedCount > 0)
        {
            // Nenhum MDF-e interpretado e há itens ilegíveis: o formato dos títulos mudou
            throw new InvalidDataException($"Nenhum dos {listing.SkippedCount} itens candidatos da listagem de {ListingUrl} pôde ser interpretado.");
        }

        return new ListingCollection(listing.Publications, listing.EntryCount, listing.SkippedCount);
    }
}
