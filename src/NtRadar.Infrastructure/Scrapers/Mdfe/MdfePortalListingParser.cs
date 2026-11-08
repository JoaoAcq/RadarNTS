using NtRadar.Application.Features.Collection;
using NtRadar.Infrastructure.Scrapers.Cte;

namespace NtRadar.Infrastructure.Scrapers.Mdfe;

// Parser da listagem de Notas Técnicas do MDF-e. A fonte estável e estática é a página do portal CT-e
// (o portal oficial do MDF-e em dfe-portal.svrs.rs.gov.br não traz data de publicação e baixa os PDFs por JavaScript),
// que mistura CT-e, BP-e e MDF-e: reaproveita o parser do CT-e filtrando só as entradas do MDF-e.
// Formato de número/versão idêntico ao do CT-e ("AAAA.NNN", "NTC AAAA.NNN" para notas conjuntas que citam o MDF-e).
public static class MdfePortalListingParser
{
    public const string CategoryCode = "MDFE";

    public static IReadOnlyList<CollectedPublication> Parse(string? html, Uri baseUri, int minimumYear)
    {
        return ParseListing(html, baseUri, minimumYear).Publications;
    }

    public static CtePortalListing ParseListing(string? html, Uri baseUri, int minimumYear)
    {
        return CtePortalListingParser.ParseListing(html, baseUri, minimumYear, CtePortalListingParser.DfeKind.Mdfe);
    }
}
