using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NtRadar.Application.Features.Collection;
using NtRadar.Infrastructure.Scrapers.Common;

namespace NtRadar.Infrastructure.Scrapers.Cte;

// Scraper do portal CT-e: baixa a listagem de Notas Técnicas e delega a interpretação ao parser.
// Isolado das demais fontes; falhas (HTTP ou página sem a listagem) são sinalizadas por exceção.
public sealed class CtePortalScraper(HttpClient httpClient, IOptions<CtePortalOptions> options, ILogger<CtePortalScraper> logger) : INoteSourceScraper
{
    public static readonly Uri BaseUri = new("https://www.cte.fazenda.gov.br/portal/");

    public static readonly Uri ListingUrl = new("https://www.cte.fazenda.gov.br/portal/listaConteudo.aspx?tipoConteudo=Y0nErnoZpsg=");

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

        var listing = CtePortalListingParser.ParseListing(html, BaseUri, options.Value.MinimumYear);
        if (!listing.HasListingContainer && listing.EntryCount == 0)
        {
            throw new InvalidDataException($"A página de {ListingUrl} não contém a listagem de Notas Técnicas esperada.");
        }

        if (listing.Publications.Count == 0 && listing.SkippedCount > 0)
        {
            // Nenhum CT-e interpretado e há itens ilegíveis: o formato dos títulos mudou
            throw new InvalidDataException($"Nenhum dos {listing.SkippedCount} itens candidatos da listagem de {ListingUrl} pôde ser interpretado.");
        }

        return new ListingCollection(listing.Publications, listing.EntryCount, listing.SkippedCount);
    }
}
