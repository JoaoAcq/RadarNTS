using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using NtRadar.Application.Features.Collection;
using NtRadar.Domain.Common;

namespace NtRadar.Infrastructure.Scrapers.Common;

// Resultado da classificação de uma entrada pelo scraper dono do DF-e.
internal enum DfeClassification
{
    Match,
    Other,
    Ambiguous,
}

internal delegate DfeClassification DfeClassifier(string titleType, string description, bool isJoint);

// Fonte compartilhada: a página de NTs do portal CT-e, que também publica as do MDF-e.
internal static class DfeSharedPortal
{
    public static readonly Uri BaseUri = new("https://www.cte.fazenda.gov.br/portal/");

    public static readonly Uri ListingUrl = new("https://www.cte.fazenda.gov.br/portal/listaConteudo.aspx?tipoConteudo=Y0nErnoZpsg=");
}

// Leitura genérica da listagem por ano (HTML -> publicações), sem regra de tipo: quem decide se uma entrada
// pertence ao seu DF-e é o classificador passado pelo parser de cada scraper (Cte, Mdfe), que não dependem entre si.
// Formato de CollectedPublication.Number: "AAAA.NNN" ("2026_002" é normalizado) ou "NTC AAAA.NNN" para
// notas conjuntas (inclusive "DFe - Nota Técnica ..."). Version vem sem "v"/"v." (ex.: "1.00", "1.14b").
// Duplicatas de (número, versão) ficam com a primeira ocorrência.
// Lança InvalidDataException quando há listagem mas nenhuma seção de ano (layout alterado).
internal static partial class DfeYearListingReader
{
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

    [GeneratedRegex(@"(?<![A-Za-z])v[.\-]?\s*(?<version>\d{1,2}(?!\d)[.\-]\d+(?:\.\d+)*[a-z]?)(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VersionRegex();

    [GeneratedRegex(@"(?<![A-Za-z])v(?:\.|\d|ers[aã]o)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VersionMarkerRegex();

    // Título da seção: só o ano (ex.: "2026")
    [GeneratedRegex(@"^\d{4}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex YearTitleRegex();

    private enum EntryOutcome
    {
        Parsed,
        Excluded,
        Ambiguous,
        Skipped,
    }

    // includeAmbiguous: entradas ambíguas entram nas publicações (padrão do CT-e) além de serem contadas.
    public static DfeListing Read(string? html, Uri baseUri, int minimumYear, string categoryCode, DfeClassifier classify, bool includeAmbiguous, Action<string>? onAmbiguous = null)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        ArgumentNullException.ThrowIfNull(classify);

        if (string.IsNullOrWhiteSpace(html))
        {
            return new DfeListing(false, 0, 0, 0, 0, 0, []);
        }

        var document = new HtmlParser().ParseDocument(html);
        var hasContainer = document.QuerySelector(ListingContainerSelector) is not null;

        var nodes = document.QuerySelectorAll(SectionSelector + ", " + EntrySelector);
        var publications = new List<CollectedPublication>();
        var seen = new HashSet<(string Number, string? Version)>();
        var foundYearSection = false;
        var insideScope = false;
        int entryCount = 0, excluded = 0, duplicates = 0, skipped = 0, ambiguous = 0;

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
            var outcome = TryParseEntry(node, baseUri, categoryCode, classify, includeAmbiguous, out var publication);
            if (outcome == EntryOutcome.Excluded)
            {
                excluded++;
                continue;
            }

            if (outcome == EntryOutcome.Skipped)
            {
                skipped++;
                continue;
            }

            if (outcome == EntryOutcome.Ambiguous)
            {
                ambiguous++;
                onAmbiguous?.Invoke(PortalHtml.Normalize(node.TextContent));
            }

            if (publication is null)
            {
                continue;
            }

            if (seen.Add((publication.Number, publication.Version)))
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

        return new DfeListing(hasContainer, entryCount, excluded, duplicates, skipped, ambiguous, publications);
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

    private static EntryOutcome TryParseEntry(
        IElement titleSpan,
        Uri baseUri,
        string categoryCode,
        DfeClassifier classify,
        bool includeAmbiguous,
        [NotNullWhen(true)] out CollectedPublication? publication)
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
            var classification = classify(match.Groups["pre"].Value, description, isJoint);
            if (classification == DfeClassification.Other)
            {
                return EntryOutcome.Excluded;
            }

            var isAmbiguous = classification == DfeClassification.Ambiguous;
            if (isAmbiguous && !includeAmbiguous)
            {
                return EntryOutcome.Ambiguous;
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
            var version = versionMatch.Success ? NoteVersionNumber.Canonicalize(versionMatch.Groups["version"].Value) : null;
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
                categoryCode,
                string.IsNullOrEmpty(description) ? entryTitle : description);
            return isAmbiguous ? EntryOutcome.Ambiguous : EntryOutcome.Parsed;
        }
        catch (RegexMatchTimeoutException)
        {
            return EntryOutcome.Skipped;
        }
    }
}
