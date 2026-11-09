using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NtRadar.Application.Features.Collection;
using NtRadar.Infrastructure.Scrapers.Common;

namespace NtRadar.Infrastructure.Scrapers.Nfse;

// Scraper das NTs SE/CGNFS-e da NFS-e Nacional (portal gov.br, Plone): lê a visão folder_summary_view de cada pasta
// configurada (seguindo a paginação) e delega a interpretação ao parser. Qualquer pasta que falhe lança exceção;
// o isolamento entre fontes é feito pelo Worker.
public sealed class NfsePortalScraper(HttpClient httpClient, IOptions<NfsePortalOptions> options, ILogger<NfsePortalScraper> logger) : INoteSourceScraper
{
    // Trava de segurança contra paginação infinita
    private const int MaxPagesPerFolder = 20;

    public string SourceName => "nfse-portal";

    public string CategoryCode => NfsePortalListingParser.CategoryCode;

    public static HttpClientHandler CreatePrimaryHandler()
    {
        return new HttpClientHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 10,
            AutomaticDecompression = DecompressionMethods.All,
        };
    }

    public async Task<IReadOnlyList<CollectedPublication>> CollectAsync(CancellationToken cancellationToken)
    {
        var listing = await FetchListingAsync(cancellationToken);
        if (listing.SkippedCount > 0)
        {
            logger.LogWarning(
                "Scraper {SourceName}: {SkippedCount} de {EntryCount} itens da listagem foram descartados por não poderem ser interpretados.",
                SourceName,
                listing.SkippedCount,
                listing.EntryCount);
        }

        return listing.Publications;
    }

    // Para a limpeza do banco: anexos, guias e duplicatas não contam como descartados
    public async Task<ListingCollection> CollectForMaintenanceAsync(CancellationToken cancellationToken)
    {
        var listing = await FetchListingAsync(cancellationToken);
        return new ListingCollection(listing.Publications, listing.EntryCount, listing.SkippedCount);
    }

    private async Task<NfseListing> FetchListingAsync(CancellationToken cancellationToken)
    {
        var items = new List<NfseItem>();
        foreach (var folder in options.Value.GetFolderUrls())
        {
            items.AddRange(await FetchFolderAsync(folder, cancellationToken));
        }

        var listing = NfsePortalListingParser.Interpret(items, options.Value.MinimumYear);
        if (listing.Publications.Count == 0 && listing.SkippedCount > 0)
        {
            // Nenhuma NT interpretada e há itens ilegíveis: o formato dos títulos mudou
            throw new InvalidDataException($"Nenhum dos {listing.SkippedCount} itens candidatos da NFS-e Nacional pôde ser interpretado.");
        }

        return listing;
    }

    private async Task<IReadOnlyList<NfseItem>> FetchFolderAsync(Uri folder, CancellationToken cancellationToken)
    {
        var items = new List<NfseItem>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Uri? current = folder;

        while (current is not null && visited.Count < MaxPagesPerFolder && visited.Add(current.AbsoluteUri))
        {
            using var response = await httpClient.GetAsync(current, cancellationToken);
            response.EnsureSuccessStatusCode();

            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            var html = PortalHtml.Decode(bytes, response.Content.Headers.ContentType?.CharSet);

            var page = NfsePortalListingParser.ReadPage(html, current);
            if (!page.HasListingContainer && page.Items.Count == 0)
            {
                throw new InvalidDataException($"A página de {current} não contém a listagem esperada do portal NFS-e.");
            }

            items.AddRange(page.Items);

            // Só segue a paginação dentro do mesmo host da pasta configurada
            current = page.NextPage is { } next && string.Equals(next.Host, folder.Host, StringComparison.OrdinalIgnoreCase) ? next : null;
        }

        return items;
    }
}
