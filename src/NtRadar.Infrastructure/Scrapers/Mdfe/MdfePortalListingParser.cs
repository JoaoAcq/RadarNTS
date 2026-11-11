using System.Text.RegularExpressions;
using NtRadar.Application.Features.Collection;
using NtRadar.Infrastructure.Scrapers.Common;

namespace NtRadar.Infrastructure.Scrapers.Mdfe;

// Parser da listagem de Notas Técnicas do MDF-e. A fonte estável e estática é a página de NTs do portal CT-e
// (o portal oficial do MDF-e em dfe-portal.svrs.rs.gov.br não traz data de publicação e baixa os PDFs por JavaScript),
// que mistura CT-e, BP-e e MDF-e: usa a leitura compartilhada (DfeYearListingReader) com a classificação própria do MDF-e.
// MDF-e é mais estrito que CT-e: o tipo no título manda; sem tipo, só a descrição classifica, e sem pista
// alguma a nota é ambígua (não entra, mas conta em AmbiguousCount). Descrição que cita MDF-e e outro DF-e só vale
// para nota conjunta. Formato de número/versão: "AAAA.NNN", "NTC AAAA.NNN" para notas conjuntas.
public static partial class MdfePortalListingParser
{
    public const string CategoryCode = "MDFE";

    [GeneratedRegex(@"(?<![A-Za-z])MDF-?e(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MdfeTypeRegex();

    [GeneratedRegex(@"(?<![A-Za-z])(?:CT-?e|BP-?e)(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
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
        return DfeYearListingReader.Read(html, baseUri, minimumYear, CategoryCode, Classify, includeAmbiguous: false, onAmbiguous);
    }

    private static DfeClassification Classify(string titleType, string description, bool isJoint)
    {
        if (MdfeTypeRegex().IsMatch(titleType))
        {
            return DfeClassification.Match;
        }

        if (OtherTypeRegex().IsMatch(titleType))
        {
            return DfeClassification.Other;
        }

        if (MdfeTypeRegex().IsMatch(description))
        {
            return isJoint || !OtherTypeRegex().IsMatch(description) ? DfeClassification.Match : DfeClassification.Other;
        }

        if (OtherTypeRegex().IsMatch(description))
        {
            return DfeClassification.Other;
        }

        // NT conjunta sem pista de tipo (ex.: "Nota Técnica Conjunta 2025.001" do CNPJ alfanumérico, F-002): a página é do CT-e,
        // então ela entra como CT-e; o MDF-e a descarta de propósito (não conta como listagem parcial na limpeza)
        return isJoint ? DfeClassification.Other : DfeClassification.Ambiguous;
    }
}
