using System.Text.RegularExpressions;
using NtRadar.Application.Features.Collection;
using NtRadar.Infrastructure.Scrapers.Common;

namespace NtRadar.Infrastructure.Scrapers.Cte;

// Parser da listagem de Notas Técnicas do portal CT-e (HTML -> publicações). A leitura por ano é compartilhada
// (DfeYearListingReader); aqui só a classificação de tipo do CT-e:
//   - só CT-e é devolvido; BP-e e MDF-e são contados em ExcludedByTypeCount (o MDF-e tem scraper próprio);
//   - título sem tipo ("Nota Técnica 2026.005_v1.00") é classificado pela descrição que vem após o link;
//   - sem pista alguma assume CT-e (a página é a do CT-e), mas a entrada é contada em AmbiguousCount;
//   - só seções com ano >= minimumYear são lidas.
public static partial class CtePortalListingParser
{
    public const string CategoryCode = "CTE";

    public const string JointNotePrefix = DfeYearListingReader.JointNotePrefix;

    [GeneratedRegex(@"(?<![A-Za-z])CT-?e(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CteTypeRegex();

    [GeneratedRegex(@"(?<![A-Za-z])(?:BP-?e|MDF-?e)(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex OtherTypeRegex();

    public static IReadOnlyList<CollectedPublication> Parse(string? html, Uri baseUri, int minimumYear)
    {
        return ParseListing(html, baseUri, minimumYear).Publications;
    }

    public static DfeListing ParseListing(string? html, Uri baseUri, int minimumYear)
    {
        return ParseListing(html, baseUri, minimumYear, onAmbiguous: null);
    }

    internal static DfeListing ParseListing(string? html, Uri baseUri, int minimumYear, Action<string>? onAmbiguous)
    {
        return DfeYearListingReader.Read(html, baseUri, minimumYear, CategoryCode, Classify, includeAmbiguous: true, onAmbiguous);
    }

    // Tipo no título manda; sem tipo, a descrição decide; sem pista alguma, ambígua (entra como CT-e)
    private static DfeClassification Classify(string titleType, string description, bool isJoint)
    {
        if (CteTypeRegex().IsMatch(titleType))
        {
            return DfeClassification.Match;
        }

        if (OtherTypeRegex().IsMatch(titleType))
        {
            return DfeClassification.Other;
        }

        if (CteTypeRegex().IsMatch(description))
        {
            return DfeClassification.Match;
        }

        if (OtherTypeRegex().IsMatch(description))
        {
            return DfeClassification.Other;
        }

        // NT conjunta sem pista de tipo (ex.: "Nota Técnica Conjunta 2025.001" do CNPJ alfanumérico, F-002): a página é do CT-e,
        // então ela entra como CT-e; o MDF-e a descarta de propósito (não conta como listagem parcial na limpeza)
        return isJoint ? DfeClassification.Match : DfeClassification.Ambiguous;
    }
}
