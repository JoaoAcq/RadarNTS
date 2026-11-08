using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using NtRadar.Application.Features.Collection;

namespace NtRadar.Infrastructure.Scrapers.Nfe;

// Parser puro da listagem de Notas Técnicas do portal NF-e/NFC-e (HTML -> publicações).
// Lê só a seção "Documentos vigentes"; itens que não puderem ser interpretados são descartados.
// Lança InvalidDataException quando há listagem mas falta a seção de vigentes (layout alterado).
//
// Formato de CollectedPublication.Number (reutilizável pelas demais fontes):
//   - Nota Técnica regular:  "AAAA.NNN"      (ex.: "2025.001")
//   - Nota Técnica Conjunta: "NTC AAAA.NNN"  (ex.: "NTC 2025.001")
//   - Nota Técnica NFC-e:    "NFCE AAAA.NNN" (ex.: "NFCE 2014.003")
// O prefixo "NTC " evita colisão entre a nota conjunta e a regular de mesmo número.
// Version vem sem o prefixo "v." (ex.: "1.10", "1.02b") e é nula só quando o título não traz versão.
public static partial class NfePortalListingParser
{
    public const string CategoryCode = "NFE";

    // Contêiner do bloco de conteúdo da página de listagem
    private const string ListingContainerSelector = "div.indentacaoConteudo";

    // Cada item da listagem é um span com o título dentro do link para o arquivo
    private const string EntrySelector = "span.tituloConteudo";

    // Título de cada seção da página ("Documentos vigentes", "Documentos não vigentes"); as seções são irmãs
    private const string SectionSelector = "p.tituloSessao";

    // Só a seção de documentos vigentes interessa: são as NTs que ainda precisam ser implementadas
    private const string CurrentSectionTitle = "documentos vigentes";

    // Prefixo do número das notas técnicas conjuntas
    public const string JointNotePrefix = "NTC ";

    // Prefixo do número das notas técnicas específicas da NFC-e (numeração própria)
    public const string NfceNotePrefix = "NFCE ";

    // Formatos aceitos (exemplos reais):
    //   "Nota Técnica 2026.007 v.1.10 - Publicada em 01/10/2026"
    //   "Nota Técnica 2021.003 - v.1.50 - Publicada em 25/09/2026"
    //   "Nota Técnica 2026.001 v.1.02b - Publicada em 31/07/2026"
    //   "Nota Técnica 2025.001. v.1.03 - Corrigido - Publicada em 29/09/2025"
    //   "Nota Técnica 2019.001.v.1.70 - Publicada em 18/08/2025"
    //   "Nota Técnica Conjunta 2025.001 - Publicada em 08/05/2025" (sem versão)
    //   "Nota Técnica NT2023.002_v1.02 - Publicada em 27/10/2026"
    //   "Nota Técnica NFC-e 2014.003 - v.1.02 - Publicada em 12/01/2015"
    [GeneratedRegex(
        @"^Nota\s+T[eé]cnica(?<joint>\s+Conjunta)?(?<nfce>\s+NFC-e)?\s+(?:NT\s*)?(?<number>\d{4}\.\d{3})(?!\d)(?:\s*[._\-]?\s*v\.?\s*(?<version>\d+\.\d+[a-z]?)(?![\w]))?.*?Publicada\s+em\s+(?<date>\d{2}/\d{2}/\d{4})",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex TitleRegex();

    // Marcador de versão no título ("v.", "v1", "versão"); se presente sem versão legível, o item é descartado
    [GeneratedRegex(@"\bv(?:\.|\d|ers[aã]o)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VersionMarkerRegex();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WhitespaceRegex();

    // Atalho que devolve só as publicações interpretadas
    public static IReadOnlyList<CollectedPublication> Parse(string? html, Uri baseUri)
    {
        return ParseListing(html, baseUri).Publications;
    }

    public static NfePortalListing ParseListing(string? html, Uri baseUri)
    {
        ArgumentNullException.ThrowIfNull(baseUri);

        if (string.IsNullOrWhiteSpace(html))
        {
            return new NfePortalListing(false, 0, []);
        }

        var document = new HtmlParser().ParseDocument(html);
        var hasContainer = document.QuerySelector(ListingContainerSelector) is not null;

        // Percorre títulos de seção e itens na ordem do documento, guardando só os itens da seção vigente
        var nodes = document.QuerySelectorAll(SectionSelector + ", " + EntrySelector);
        var entries = new List<IElement>();
        var foundCurrentSection = false;
        var insideCurrentSection = false;
        foreach (var node in nodes)
        {
            if (node.LocalName == "p")
            {
                insideCurrentSection = IsCurrentSection(node.TextContent);
                foundCurrentSection |= insideCurrentSection;
            }
            else if (insideCurrentSection)
            {
                entries.Add(node);
            }
        }

        if (!foundCurrentSection && (hasContainer || nodes.Length > 0))
        {
            // Há listagem, mas sem a seção de vigentes: o layout mudou; não devolve tudo em silêncio
            throw new InvalidDataException("A página de Notas Técnicas não contém a seção \"Documentos vigentes\" (layout alterado?).");
        }

        var publications = new List<CollectedPublication>(entries.Count);
        foreach (var entry in entries)
        {
            if (TryParseEntry(entry, baseUri, out var publication))
            {
                publications.Add(publication);
            }
        }

        return new NfePortalListing(hasContainer, entries.Count, publications);
    }

    // Compara o título da seção sem acentos, sem diferença de caixa e com espaços colapsados
    private static bool IsCurrentSection(string? title)
    {
        var decomposed = Normalize(title).Normalize(NormalizationForm.FormD);
        var plain = new string(decomposed.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        return string.Equals(plain, CurrentSectionTitle, StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryParseEntry(IElement titleSpan, Uri baseUri, [NotNullWhen(true)] out CollectedPublication? publication)
    {
        publication = null;

        var anchor = titleSpan.Closest("a");
        var href = anchor?.GetAttribute("href")?.Trim();
        if (anchor is null || string.IsNullOrEmpty(href))
        {
            return false;
        }

        if (!Uri.TryCreate(baseUri, href, out var pdfUrl)
            || (pdfUrl.Scheme != Uri.UriSchemeHttps && pdfUrl.Scheme != Uri.UriSchemeHttp))
        {
            return false;
        }

        var entryTitle = Normalize(titleSpan.TextContent);
        Match match;
        bool hasVersionMarker;
        try
        {
            match = TitleRegex().Match(entryTitle);
            hasVersionMarker = VersionMarkerRegex().IsMatch(entryTitle);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }

        if (!match.Success)
        {
            return false;
        }

        if (!DateOnly.TryParseExact(match.Groups["date"].Value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var publishedOn))
        {
            return false;
        }

        var version = match.Groups["version"].Success ? match.Groups["version"].Value : null;
        if (version is null && hasVersionMarker)
        {
            // O título indica versão, mas em formato não reconhecido: melhor descartar do que gravar sem versão
            return false;
        }

        var prefix = match.Groups["joint"].Success ? JointNotePrefix
            : match.Groups["nfce"].Success ? NfceNotePrefix
            : string.Empty;
        var number = prefix + match.Groups["number"].Value;

        // O título da NT é a descrição exibida após o link; sem descrição, usa o texto do próprio item
        var description = ReadDescription(anchor);
        var title = string.IsNullOrEmpty(description) ? entryTitle : description;

        publication = new CollectedPublication(
            number,
            version,
            publishedOn,
            pdfUrl,
            CategoryCode,
            title);
        return true;
    }

    // Lê o texto que vem depois do link, dentro do mesmo parágrafo, até o próximo link (ignora as quebras <br />)
    private static string ReadDescription(IElement anchor)
    {
        var builder = new StringBuilder();
        for (var node = anchor.NextSibling; node is not null; node = node.NextSibling)
        {
            if (node is IElement { LocalName: "a" })
            {
                break;
            }

            builder.Append(' ').Append(node.TextContent);
        }

        return Normalize(builder.ToString());
    }

    // Colapsa espaços e remove espaços nas pontas (\s já cobre o &nbsp; / U+00A0)
    private static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        try
        {
            return WhitespaceRegex().Replace(text, " ").Trim();
        }
        catch (RegexMatchTimeoutException)
        {
            return text.Trim();
        }
    }
}
