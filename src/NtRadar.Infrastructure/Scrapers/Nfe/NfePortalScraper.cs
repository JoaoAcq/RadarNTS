using System.Net;
using System.Text;
using Microsoft.Extensions.Logging;
using NtRadar.Application.Features.Collection;

namespace NtRadar.Infrastructure.Scrapers.Nfe;

// Scraper do portal NF-e/NFC-e: baixa a listagem de Notas Técnicas e delega a interpretação ao parser.
// Isolado das demais fontes; falhas (HTTP ou página sem a listagem) são sinalizadas por exceção.
public sealed class NfePortalScraper(HttpClient httpClient, ILogger<NfePortalScraper> logger) : INoteSourceScraper
{
    public static readonly Uri BaseUri = new("https://www.nfe.fazenda.gov.br/portal/");

    public static readonly Uri ListingUrl = new("https://www.nfe.fazenda.gov.br/portal/listaConteudo.aspx?tipoConteudo=04BIflQt1aY=");

    public string SourceName => "nfe-portal";

    public string CategoryCode => NfePortalListingParser.CategoryCode;

    // Handler primário com cookies: o portal ASP.NET responde 302 para a mesma URL com
    // AspxAutoDetectCookieSupport=1 e, sem cookies, entra em laço de redirecionamentos
    public static HttpClientHandler CreatePrimaryHandler()
    {
        return new HttpClientHandler
        {
            UseCookies = true,
            CookieContainer = new CookieContainer(),
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 10,
            AutomaticDecompression = DecompressionMethods.All,
        };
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
        var html = Decode(bytes, response.Content.Headers.ContentType?.CharSet);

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

        return new ListingCollection(listing.Publications, listing.EntryCount, listing.EntryCount - listing.Publications.Count);
    }

    // A página declara ISO-8859-1: usa o charset do cabeçalho; sem ele, tenta UTF-8 estrito e cai para Latin-1
    private static string Decode(byte[] bytes, string? charset)
    {
        if (!string.IsNullOrWhiteSpace(charset))
        {
            try
            {
                return Encoding.GetEncoding(charset.Trim('"', ' ')).GetString(bytes);
            }
            catch (ArgumentException)
            {
                // charset desconhecido: segue para a detecção abaixo
            }
        }

        try
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }
}
