using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using NtRadar.Application.Features.Collection;
using NtRadar.Domain.Common;
using NtRadar.Infrastructure.Scrapers.Common;

namespace NtRadar.Infrastructure.Scrapers.Nfse;

// Parser da listagem folder_summary_view do portal gov.br/nfse (Plone): um <article class="tileItem"> por item, com título
// (link), "Última modificação dd/mm/aaaa HHhMM" e descrição. Mistura NTs, anexos (xlsx), esquemas (XSD/zip), guias e subpastas.
// Regras: só NT (título ou nome do arquivo com "nota técnica"/"NT nnn"); número "CGNFSE NNN"; versão do título ou do nome
// ("v-1.01", "v1-02" => "1.02"); data: título por extenso, depois yyyymmdd do nome do arquivo, depois última modificação;
// o PDF é <item>/@@download/file. Duplicatas de (número, versão) ficam com o arquivo .pdf (ou o primeiro).
public static partial class NfsePortalListingParser
{
    public const string CategoryCode = "NFSE";

    private static readonly string[] NonPdfExtensions = [".xlsx", ".xls", ".zip", ".xsd", ".xml", ".doc", ".docx", ".odt", ".ods", ".csv", ".rar", ".7z"];

    private static readonly Dictionary<string, int> Months = new(StringComparer.OrdinalIgnoreCase)
    {
        ["janeiro"] = 1,
        ["fevereiro"] = 2,
        ["marco"] = 3,
        ["abril"] = 4,
        ["maio"] = 5,
        ["junho"] = 6,
        ["julho"] = 7,
        ["agosto"] = 8,
        ["setembro"] = 9,
        ["outubro"] = 10,
        ["novembro"] = 11,
        ["dezembro"] = 12,
    };

    [GeneratedRegex(@"nota[\s_-]*t[eé]cnica|(?<![A-Za-z])nt(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NoteHintRegex();

    [GeneratedRegex(@"(?:nota[\s_-]*t[eé]cnica|(?<![A-Za-z])nt(?![A-Za-z]))[^\d]{0,40}?(?<number>\d{1,3})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NumberRegex();

    [GeneratedRegex(@"(?<![A-Za-z])(?:v|vers[aã]o)[\s._-]*(?<major>\d+)[.\-_](?<minor>\d+)(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VersionRegex();

    [GeneratedRegex(@"(?<![\d/])(?<day>\d{1,2})\s*[º°]?\s+de\s+(?<month>\p{L}+)\s+de\s+(?<year>\d{4})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TitleDateRegex();

    [GeneratedRegex(@"(?<!\d)(?<year>20\d{2})(?<month>\d{2})(?<day>\d{2})(?!\d)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FilenameDateRegex();

    [GeneratedRegex(@"(?<day>\d{2})/(?<month>\d{2})/(?<year>\d{4})", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LastModifiedRegex();

    [GeneratedRegex(@"^\s*(?:anexo|esquemas?\b|xsd\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AnnexTitleRegex();

    private enum Outcome
    {
        Excluded,
        Skipped,
        Page,
        File,
    }

    private sealed record Candidate(Outcome Outcome, (string Number, string? Version) Key = default, CollectedPublication? Publication = null, bool IsPdf = false);

    // Atalho para uma única página
    public static NfseListing Parse(string? html, Uri pageUri, int minimumYear)
    {
        var page = ReadPage(html, pageUri);
        var listing = Interpret(page.Items, minimumYear);
        return listing with { HasListingContainer = page.HasListingContainer };
    }

    public static NfsePage ReadPage(string? html, Uri pageUri)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return new NfsePage(false, [], null);
        }

        var document = new HtmlParser().ParseDocument(html);
        var items = document.QuerySelectorAll("article.tileItem").Select(article => ReadItem(article, pageUri)).ToList();
        var nextHref = document.QuerySelector(".listingBar a.proximo")?.GetAttribute("href");
        Uri? next = nextHref is not null && Uri.TryCreate(pageUri, nextHref, out var nextUri) ? nextUri : null;

        return new NfsePage(document.QuerySelector("#content-core") is not null, items, next);
    }

    public static NfseListing Interpret(IReadOnlyList<NfseItem> items, int minimumYear)
    {
        var excluded = 0;
        var skipped = 0;
        var duplicates = 0;
        var files = new Dictionary<(string Number, string? Version), (CollectedPublication Publication, bool IsPdf)>();
        var order = new List<(string Number, string? Version)>();
        var pages = new List<(string Number, string? Version)>();

        foreach (var item in items)
        {
            var candidate = Classify(item);
            switch (candidate.Outcome)
            {
                case Outcome.Excluded:
                    excluded++;
                    break;
                case Outcome.Skipped:
                    skipped++;
                    break;
                case Outcome.Page:
                    pages.Add(candidate.Key);
                    break;
                default:
                    if (files.TryGetValue(candidate.Key, out var existing))
                    {
                        duplicates++;
                        if (candidate.IsPdf && !existing.IsPdf)
                        {
                            files[candidate.Key] = (candidate.Publication!, true);
                        }
                    }
                    else
                    {
                        files[candidate.Key] = (candidate.Publication!, candidate.IsPdf);
                        order.Add(candidate.Key);
                    }

                    break;
            }
        }

        // NT que aparece só como página (sem arquivo): não há PDF para baixar; se o arquivo existe, é só repetição
        foreach (var key in pages)
        {
            if (files.ContainsKey(key))
            {
                duplicates++;
            }
            else
            {
                skipped++;
            }
        }

        var publications = order.Select(key => files[key].Publication).Where(p => p.PublishedOn.Year >= minimumYear).ToList();
        return new NfseListing(true, items.Count, excluded, duplicates, skipped, publications);
    }

    private static NfseItem ReadItem(IElement article, Uri pageUri)
    {
        var anchor = article.QuerySelector("a.summary") ?? article.QuerySelector("h2 a");
        var href = anchor?.GetAttribute("href");
        Uri? url = href is not null && Uri.TryCreate(pageUri, href, out var parsed) ? parsed : null;

        DateOnly? lastModified = null;
        var byLine = PortalHtml.Normalize(article.QuerySelector(".documentByLine")?.TextContent);
        var match = LastModifiedRegex().Match(byLine);
        if (match.Success && TryDate(match, out var date))
        {
            lastModified = date;
        }

        return new NfseItem(
            PortalHtml.Normalize(anchor?.TextContent),
            PortalHtml.Normalize(article.QuerySelector(".description")?.TextContent),
            url,
            anchor?.GetAttribute("title")?.Trim() ?? string.Empty,
            lastModified);
    }

    private static Candidate Classify(NfseItem item)
    {
        if (item.Url is null)
        {
            return new Candidate(Outcome.Excluded);
        }

        var path = item.Url.AbsolutePath.TrimEnd('/');
        if (path.EndsWith("/view", StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^"/view".Length];
        }

        var filename = Uri.UnescapeDataString(path[(path.LastIndexOf('/') + 1)..]);
        var extension = Path.GetExtension(filename).ToLowerInvariant();
        var isPdf = extension == ".pdf";
        var stem = isPdf ? filename[..^4] : filename;

        if (NonPdfExtensions.Contains(extension) || AnnexTitleRegex().IsMatch(item.Title))
        {
            return new Candidate(Outcome.Excluded);
        }

        if (!NoteHintRegex().IsMatch(item.Title) && !NoteHintRegex().IsMatch(stem))
        {
            return new Candidate(Outcome.Excluded);
        }

        var number = FirstNumber(item.Title) ?? FirstNumber(stem);
        var date = TitleDate(item.Title) ?? FilenameDate(stem) ?? item.LastModified;
        if (number is null || date is null)
        {
            return new Candidate(Outcome.Skipped);
        }

        var version = Version(item.Title) ?? Version(stem);
        var key = ($"CGNFSE {number.Value:D3}", version);

        var isFile = string.Equals(item.Kind, "File", StringComparison.OrdinalIgnoreCase) || (item.Kind.Length == 0 && isPdf);
        if (!isFile)
        {
            return new Candidate(Outcome.Page, key);
        }

        var builder = new UriBuilder(item.Url) { Path = path + "/@@download/file", Query = string.Empty, Fragment = string.Empty };
        var title = item.Title.Length > 0 ? item.Title : stem;
        var publication = new CollectedPublication(key.Item1, version, date.Value, builder.Uri, CategoryCode, title);
        return new Candidate(Outcome.File, key, publication, isPdf);
    }

    private static int? FirstNumber(string text)
    {
        var match = NumberRegex().Match(text);
        return match.Success && int.TryParse(match.Groups["number"].Value, CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    private static string? Version(string text)
    {
        var match = VersionRegex().Match(text);
        return match.Success ? NoteVersionNumber.Canonicalize($"{match.Groups["major"].Value}.{match.Groups["minor"].Value}") : null;
    }

    private static DateOnly? TitleDate(string text)
    {
        foreach (Match match in TitleDateRegex().Matches(text))
        {
            if (Months.TryGetValue(RemoveDiacritics(match.Groups["month"].Value), out var month)
                && TryDate(int.Parse(match.Groups["year"].Value, CultureInfo.InvariantCulture), month, int.Parse(match.Groups["day"].Value, CultureInfo.InvariantCulture), out var date))
            {
                return date;
            }
        }

        return null;
    }

    private static DateOnly? FilenameDate(string text)
    {
        foreach (Match match in FilenameDateRegex().Matches(text))
        {
            if (TryDate(match, out var date))
            {
                return date;
            }
        }

        return null;
    }

    private static bool TryDate(Match match, out DateOnly date)
    {
        return TryDate(
            int.Parse(match.Groups["year"].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups["month"].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups["day"].Value, CultureInfo.InvariantCulture),
            out date);
    }

    private static bool TryDate(int year, int month, int day, out DateOnly date)
    {
        date = default;
        if (year < 1 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month))
        {
            return false;
        }

        date = new DateOnly(year, month, day);
        return true;
    }

    private static string RemoveDiacritics(string text)
    {
        var builder = new StringBuilder();
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }
}
