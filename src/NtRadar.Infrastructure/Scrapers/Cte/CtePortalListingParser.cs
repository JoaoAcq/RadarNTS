using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using NtRadar.Application.Features.Collection;
using NtRadar.Infrastructure.Scrapers.Common;

namespace NtRadar.Infrastructure.Scrapers.Cte;

// Parser puro da listagem de Notas Técnicas do portal CT-e (HTML -> publicações).
// A página é organizada por ano (sem seção "vigentes") e mistura documentos de vários DF-e:
//   - só CT-e é devolvido; BP-e e MDF-e são contados em ExcludedByTypeCount (o MDF-e tem scraper próprio);
//   - título sem tipo ("Nota Técnica 2026.005_v1.00") é classificado pela descrição que vem após o link;
//   - só seções com ano >= minimumYear são lidas.
// Formato de CollectedPublication.Number: "AAAA.NNN" ("2026_002" é normalizado) ou "NTC AAAA.NNN" para
// notas conjuntas (inclusive "DFe - Nota Técnica ..."), como no NF-e. Version vem sem "v"/"v." (ex.: "1.00", "1.14b").
// Duplicatas de (número, versão) ficam com a primeira ocorrência.
// Lança InvalidDataException quando há listagem mas nenhuma seção de ano (layout alterado).
public static partial class CtePortalListingParser
{
    public const string CategoryCode = "CTE";

    public const string JointNotePrefix = "NTC ";

    private const string ListingContainerSelector = "div.indentacaoConteudo";

    private const string EntrySelector = "span.tituloConteudo";

    private const string SectionSelector = "p.tituloSessao";

    // "Nota Técnica", "Nota_Tecnica", opcionalmente com "DFe - " antes e "Conjunta" depois; <pre> pode trazer o tipo
    [GeneratedRegex(
        @"^(?<dfe>DFe\s*-\s*)?Nota[\s_]+T[eé]cnica(?<joint>\s+Conjunta)?(?<pre>.*?)(?<!\d)(?<year>\d{4})[._](?<seq>\d{3})(?!\d)(?<rest>.*?)\s*\(?\s*Publicada\s+em\s+(?<date>\d{2}/\d{2}/(?:\d{4}|\d{2}))(?!\d)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex TitleRegex();

    [GeneratedRegex(@"(?<![A-Za-z])v\.?\s*(?<version>\d+\.\d+[a-z]?)(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VersionRegex();

    [GeneratedRegex(@"(?<![A-Za-z])v(?:\.|\d|ers[aã]o)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VersionMarkerRegex();

    [GeneratedRegex(@"CT-?e", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CteTypeRegex();

    [GeneratedRegex(@"MDF-?e", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MdfeTypeRegex();

    [GeneratedRegex(@"CT-?e|BP-?e", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NotMdfeTypeRegex();

    [GeneratedRegex(@"BP-?e|MDF-?e", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex OtherTypeRegex();

    // Título da seção: só o ano (ex.: "2026")
    [GeneratedRegex(@"^\d{4}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex YearTitleRegex();

    // Qual DF-e a leitura deve devolver: a página do CT-e também lista as NTs do MDF-e (ver MdfePortalListingParser)
    internal enum DfeKind
    {
        Cte,
        Mdfe,
    }

    private enum EntryOutcome
    {
        Parsed,
        Excluded,
        Skipped,
    }

    public static IReadOnlyList<CollectedPublication> Parse(string? html, Uri baseUri, int minimumYear)
    {
        return ParseListing(html, baseUri, minimumYear).Publications;
    }

    public static CtePortalListing ParseListing(string? html, Uri baseUri, int minimumYear)
    {
        return ParseListing(html, baseUri, minimumYear, DfeKind.Cte);
    }

    internal static CtePortalListing ParseListing(string? html, Uri baseUri, int minimumYear, DfeKind kind)
    {
        ArgumentNullException.ThrowIfNull(baseUri);

        if (string.IsNullOrWhiteSpace(html))
        {
            return new CtePortalListing(false, 0, 0, 0, 0, []);
        }

        var document = new HtmlParser().ParseDocument(html);
        var hasContainer = document.QuerySelector(ListingContainerSelector) is not null;

        var nodes = document.QuerySelectorAll(SectionSelector + ", " + EntrySelector);
        var publications = new List<CollectedPublication>();
        var seen = new HashSet<(string Number, string? Version)>();
        var foundYearSection = false;
        var insideScope = false;
        int entryCount = 0, excluded = 0, duplicates = 0, skipped = 0;

        foreach (var node in nodes)
        {
            if (node.LocalName == "p")
            {
                var isYear = TryReadYear(node.TextContent, out var year);
                foundYearSection |= isYear;
                insideScope = isYear && year >= minimumYear;
                continue;
            }

            if (!insideScope)
            {
                continue;
            }

            entryCount++;
            var outcome = TryParseEntry(node, baseUri, kind, out var publication);
            if (outcome == EntryOutcome.Excluded)
            {
                excluded++;
            }
            else if (outcome == EntryOutcome.Skipped || publication is null)
            {
                skipped++;
            }
            else if (seen.Add((publication.Number, publication.Version)))
            {
                publications.Add(publication);
            }
            else
            {
                duplicates++;
            }
        }

        if (!foundYearSection && (hasContainer || nodes.Length > 0))
        {
            throw new InvalidDataException("A página de Notas Técnicas do CT-e/MDF-e não contém seções por ano (layout alterado?).");
        }

        return new CtePortalListing(hasContainer, entryCount, excluded, duplicates, skipped, publications);
    }

    private static bool TryReadYear(string? title, out int year)
    {
        year = 0;
        try
        {
            var text = PortalHtml.Normalize(title);
            return YearTitleRegex().IsMatch(text) && int.TryParse(text, CultureInfo.InvariantCulture, out year);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    private static EntryOutcome TryParseEntry(IElement titleSpan, Uri baseUri, DfeKind kind, [NotNullWhen(true)] out CollectedPublication? publication)
    {
        publication = null;
        var entryTitle = PortalHtml.Normalize(titleSpan.TextContent);
        var anchor = titleSpan.Closest("a");
        var description = anchor is null ? string.Empty : PortalHtml.ReadDescription(anchor);

        try
        {
            var match = TitleRegex().Match(entryTitle);
            if (!match.Success)
            {
                return EntryOutcome.Skipped;
            }

            var isJoint = match.Groups["joint"].Success || match.Groups["dfe"].Success;
            if (!(kind == DfeKind.Cte ? IsCte(match.Groups["pre"].Value, description) : IsMdfe(match.Groups["pre"].Value, description, isJoint)))
            {
                return EntryOutcome.Excluded;
            }

            var href = anchor?.GetAttribute("href")?.Trim();
            if (string.IsNullOrEmpty(href)
                || !Uri.TryCreate(baseUri, href, out var pdfUrl)
                || (pdfUrl.Scheme != Uri.UriSchemeHttps && pdfUrl.Scheme != Uri.UriSchemeHttp))
            {
                return EntryOutcome.Skipped;
            }

            var dateText = match.Groups["date"].Value;
            var dateFormat = dateText.Length == 10 ? "dd/MM/yyyy" : "dd/MM/yy";
            if (!DateOnly.TryParseExact(dateText, dateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var publishedOn))
            {
                return EntryOutcome.Skipped;
            }

            // "dd/MM/yy" é interpretado pelo calendário invariante (pivô 2029); as publicações são todas do século XXI
            if (dateText.Length == 8 && publishedOn.Year < 2000)
            {
                publishedOn = publishedOn.AddYears(100);
            }

            var rest = match.Groups["rest"].Value;
            var versionMatch = VersionRegex().Match(rest);
            var version = versionMatch.Success ? versionMatch.Groups["version"].Value : null;
            if (version is null && VersionMarkerRegex().IsMatch(rest))
            {
                // Há indicação de versão em formato não reconhecido: melhor descartar do que gravar sem versão
                return EntryOutcome.Skipped;
            }

            var number = (isJoint ? JointNotePrefix : string.Empty) + match.Groups["year"].Value + "." + match.Groups["seq"].Value;

            publication = new CollectedPublication(
                number,
                version,
                publishedOn,
                pdfUrl,
                kind == DfeKind.Cte ? CategoryCode : Mdfe.MdfePortalListingParser.CategoryCode,
                string.IsNullOrEmpty(description) ? entryTitle : description);
            return EntryOutcome.Parsed;
        }
        catch (RegexMatchTimeoutException)
        {
            return EntryOutcome.Skipped;
        }
    }

    // Tipo no título manda; sem tipo, a descrição decide; sem pista alguma, assume CT-e (a página é a do CT-e)
    private static bool IsCte(string titleType, string description)
    {
        if (CteTypeRegex().IsMatch(titleType))
        {
            return true;
        }

        if (OtherTypeRegex().IsMatch(titleType))
        {
            return false;
        }

        if (CteTypeRegex().IsMatch(description))
        {
            return true;
        }

        return !OtherTypeRegex().IsMatch(description);
    }

    // MDF-e é mais estrito que CT-e: o tipo no título manda; sem tipo, só a descrição classifica, e sem pista
    // alguma a nota é descartada (a página é a do CT-e). Descrição que cita MDF-e e outro DF-e só vale para nota conjunta.
    private static bool IsMdfe(string titleType, string description, bool isJoint)
    {
        if (MdfeTypeRegex().IsMatch(titleType))
        {
            return true;
        }

        if (NotMdfeTypeRegex().IsMatch(titleType))
        {
            return false;
        }

        return MdfeTypeRegex().IsMatch(description) && (isJoint || !NotMdfeTypeRegex().IsMatch(description));
    }
}
