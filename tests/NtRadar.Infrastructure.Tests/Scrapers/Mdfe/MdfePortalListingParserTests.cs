using NtRadar.Infrastructure.Scrapers.Mdfe;

namespace NtRadar.Infrastructure.Tests.Scrapers.Mdfe;

public sealed class MdfePortalListingParserTests
{
    private static readonly Uri BaseUri = new("https://www.cte.fazenda.gov.br/portal/");

    // Fixture real: a listagem do portal CT-e (a mesma página lista as NTs do MDF-e), salva em UTF-8
    private static string LoadFixture()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Scrapers", "Fixtures", "mdfe-notas-tecnicas.html");
        return File.ReadAllText(path);
    }

    private static string Entry(string title, string description = "Nota técnica de adequação dos leiautes do MDF-e")
    {
        return $"<p><a target=\"_blank\" href=\"exibirArquivo.aspx?conteudo=abc=\"><span class=\"tituloConteudo\">{title}</span></a><br />{description}<br /></p>";
    }

    private static string Page(string year, params string[] entries)
    {
        return $"<html><body><div class=\"indentacaoConteudo\"><p class=\"tituloSessao\">{year}</p>{string.Concat(entries)}</div></body></html>";
    }

    [Fact]
    public void ParseListing_Fixture_KeepsOnlyMdfeEntries()
    {
        var listing = MdfePortalListingParser.ParseListing(LoadFixture(), BaseUri, 2024);

        Assert.True(listing.HasListingContainer);
        // A "Nota Técnica Conjunta 2025.001" sem tipo fica com o CT-e: aqui é descartada de propósito, não ambígua (F-002)
        Assert.Equal(0, listing.AmbiguousCount);
        Assert.Equal((61, 57, 0, 0), (listing.EntryCount, listing.ExcludedByTypeCount, listing.DuplicateCount, listing.SkippedCount));
        Assert.Equal(4, listing.Publications.Count);
        Assert.All(listing.Publications, p => Assert.Equal("MDFE", p.CategoryCode));
    }

    [Fact]
    public void ParseListing_Fixture_ExtractsKnownEntries()
    {
        var items = MdfePortalListingParser.Parse(LoadFixture(), BaseUri, 2024);

        var first = Assert.Single(items, p => p.Number == "2026.001" && p.Version == "1.00");
        Assert.Equal(new DateOnly(2026, 6, 1), first.PublishedOn);
        Assert.Equal("Nota técnica de alteração de regra de validação do MDF-e", first.Title);
        Assert.Equal(new Uri("https://www.cte.fazenda.gov.br/portal/exibirArquivo.aspx?conteudo=F9WDPRCi0Bs="), first.PdfUrl);

        Assert.Single(items, p => p.Number == "2025.001" && p.Version == "1.03");
        Assert.Single(items, p => p.Number == "2024.002" && p.Version == "1.01");
        Assert.Single(items, p => p.Number == "2024.001" && p.Version == "1.02");
    }

    [Fact]
    public void ParseListing_Fixture_RespectsMinimumYear()
    {
        Assert.Single(MdfePortalListingParser.Parse(LoadFixture(), BaseUri, 2026));
        // As 3 NTs de 2024 foram republicadas em 2025 e ficam na seção 2025
        Assert.Equal(4, MdfePortalListingParser.Parse(LoadFixture(), BaseUri, 2025).Count);
    }

    [Fact]
    public void ParseListing_JointDfeNoteThatDoesNotMentionMdfe_IsExcluded()
    {
        var html = Page("2024", Entry("DFe - Nota Técnica 2024.001 - IBS/CBS - Publicada em 01/08/24", "Nota técnica conjunta para CTe, BPe, NF3e e NFCom"));

        var listing = MdfePortalListingParser.ParseListing(html, BaseUri, 2024);

        Assert.Empty(listing.Publications);
        Assert.Equal((1, 1, 0), (listing.EntryCount, listing.ExcludedByTypeCount, listing.SkippedCount));
    }

    [Fact]
    public void ParseListing_JointDfeNoteThatMentionsMdfe_GetsNtcPrefix()
    {
        var html = Page("2025", Entry("DFe - Nota Técnica 2025.001 v.1.00 - CNPJ Alfanumérico - Publicada em 01/08/2025", "Nota técnica conjunta para CTe, MDFe e NFe"));

        var item = Assert.Single(MdfePortalListingParser.Parse(html, BaseUri, 2024));

        Assert.Equal("NTC 2025.001", item.Number);
        Assert.Equal("1.00", item.Version);
    }

    [Fact]
    public void ParseListing_TypelessTitle_IsClassifiedByDescription()
    {
        var html = Page("2026", Entry("Nota Técnica 2026.007_v1.00 - Publicada em 01/10/2026", "Regras de validação do MDF-e"), Entry("Nota Técnica 2026.008_v1.00 - Publicada em 01/10/2026", "Regras de validação do CT-e"));

        var listing = MdfePortalListingParser.ParseListing(html, BaseUri, 2024);

        Assert.Equal("2026.007", Assert.Single(listing.Publications).Number);
        Assert.Equal(1, listing.ExcludedByTypeCount);
    }

    [Fact]
    public void ParseListing_TypelessTitleWithoutAnyHint_IsAmbiguous()
    {
        var listing = MdfePortalListingParser.ParseListing(Page("2026", Entry("Nota Técnica 2026.009_v1.00 - Publicada em 01/10/2026", "Atualizações gerais")), BaseUri, 2024);

        Assert.Empty(listing.Publications);
        Assert.Equal((0, 1), (listing.ExcludedByTypeCount, listing.AmbiguousCount));
    }

    [Fact]
    public void ParseListing_TypelessJointNote_IsExcludedNotAmbiguous()
    {
        var listing = MdfePortalListingParser.ParseListing(Page("2025", Entry("Nota Técnica Conjunta 2025.001 - Publicada em 08/05/2025", "CNPJ alfanumérico")), BaseUri, 2024);

        Assert.Empty(listing.Publications);
        Assert.Equal((1, 0), (listing.ExcludedByTypeCount, listing.AmbiguousCount));
    }

    [Fact]
    public void ParseListing_CteEntry_IsExcluded()
    {
        var listing = MdfePortalListingParser.ParseListing(Page("2026", Entry("Nota Técnica CT-e 2026.004 v.1.00 - Publicada em 01/10/2026", "Regras do CT-e")), BaseUri, 2024);

        Assert.Empty(listing.Publications);
        Assert.Equal(1, listing.ExcludedByTypeCount);
    }

    [Fact]
    public void ParseListing_DuplicateNumberAndVersion_KeepsFirst()
    {
        var html = Page("2026", Entry("Nota Técnica MDF-e 2026.001 v.1.00 - Publicada em 01/06/2026"), Entry("Nota Técnica MDF-e 2026.001 v.1.00 - Publicada em 02/06/2026"));

        var listing = MdfePortalListingParser.ParseListing(html, BaseUri, 2024);

        Assert.Equal(new DateOnly(2026, 6, 1), Assert.Single(listing.Publications).PublishedOn);
        Assert.Equal(1, listing.DuplicateCount);
    }

    [Fact]
    public void ParseListing_Garbage_IsSkippedOrEmpty()
    {
        var garbage = MdfePortalListingParser.ParseListing(Page("2026", Entry("Documento qualquer")), BaseUri, 2024);
        Assert.Equal((1, 1), (garbage.EntryCount, garbage.SkippedCount));

        var empty = MdfePortalListingParser.ParseListing("", BaseUri, 2024);
        Assert.Empty(empty.Publications);
        Assert.False(empty.HasListingContainer);

        Assert.Throws<InvalidDataException>(() => MdfePortalListingParser.ParseListing("<html><body><div class=\"indentacaoConteudo\">sem anos</div></body></html>", BaseUri, 2024));
    }

    [Fact]
    public void ParseListing_CaracteresInDescription_IsNotCte()
    {
        var html = Page("2026", Entry("Nota Técnica 2026.010 v.1.00 - Publicada em 01/10/2026", "Limite de caracteres do MDF-e"));

        var listing = MdfePortalListingParser.ParseListing(html, BaseUri, 2024);

        Assert.Single(listing.Publications);
        Assert.Equal(0, listing.ExcludedByTypeCount);
    }

    [Fact]
    public void ParseListing_NoTypeClue_IsAmbiguousAndNotCollected()
    {
        var html = Page("2026", Entry("Nota Técnica 2026.011 v.1.00 - Publicada em 01/10/2026", "Ajuste de caracteres"));

        var listing = MdfePortalListingParser.ParseListing(html, BaseUri, 2024);

        Assert.Equal((1, 0, 1), (listing.AmbiguousCount, listing.ExcludedByTypeCount, listing.EntryCount));
        Assert.Empty(listing.Publications);
    }
}
