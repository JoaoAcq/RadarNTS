using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NtRadar.Application.Features.Collection;
using NtRadar.Infrastructure.Scrapers.Common;

namespace NtRadar.Infrastructure.Scrapers.Nfe;

// Scraper do portal NF-e/NFC-e: baixa a listagem de Notas Técnicas e delega a interpretação ao parser.
// Isolado das demais fontes; falhas (HTTP ou página sem a listagem) são sinalizadas por exceção.
// Só devolve as publicações a partir de Scrapers:Nfe:MinimumYear (as anteriores não contam como descartadas).
public sealed class NfePortalScraper(HttpClient httpClient, IOptions<NfePortalOptions> options, ILogger<NfePortalScraper> logger) : INoteSourceScraper
{
    public static readonly Uri BaseUri = new("https://www.nfe.fazenda.gov.br/portal/");

    public static readonly Uri ListingUrl = new("https://www.nfe.fazenda.gov.br/portal/listaConteudo.aspx?tipoConteudo=04BIflQt1aY=");

    public string SourceName => "nfe-portal";

    public string CategoryCode => NfePortalListingParser.CategoryCode;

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

    // Para a limpeza do banco: devolve também a contagem de itens não interpretados, para ela recusar listagens parciais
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

        var listing = NfePortalListingParser.ParseListing(html, BaseUri);
        if (!listing.HasListingContainer && listing.EntryCount == 0)
        {
            throw new InvalidDataException($"A página de {ListingUrl} não contém a listagem de Notas Técnicas esperada.");
        }

        if (listing.EntryCount > 0 && listing.Publications.Count == 0)
        {
            // Todos os itens foram descartados: o formato dos títulos mudou
            throw new InvalidDataException($"Nenhum dos {listing.EntryCount} itens da listagem de {ListingUrl} pôde ser interpretado.");
        }

        int minimumYear = options.Value.MinimumYear;
        var current = listing.Publications.Where(publication => publication.PublishedOn.Year >= minimumYear).ToList();
        return new ListingCollection(current, listing.EntryCount, listing.EntryCount - listing.Publications.Count);
    }
}
