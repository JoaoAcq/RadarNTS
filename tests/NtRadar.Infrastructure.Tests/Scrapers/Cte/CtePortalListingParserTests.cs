using NtRadar.Application.Features.Collection;
using NtRadar.Infrastructure.Scrapers.Common;
using NtRadar.Infrastructure.Scrapers.Cte;

namespace NtRadar.Infrastructure.Tests.Scrapers.Cte;

public sealed class CtePortalListingParserTests
{
    private static readonly Uri BaseUri = new("https://www.cte.fazenda.gov.br/portal/");

    // Fixture real da listagem (bloco de conteúdo da página), salva em UTF-8
    private static string LoadFixture()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Scrapers", "Fixtures", "cte-notas-tecnicas.html");
        return File.ReadAllText(path);
    }

    private static string Entry(string title, string description = "Nota técnica de adequação dos leiautes do CT-e", string href = "exibirArquivo.aspx?conteudo=abc=")
    {
        return $"<p><a target=\"_blank\" href=\"{href}\"><span class=\"tituloConteudo\">{title}</span></a><br />{description}<br /></p>";
    }

    private static string Section(string year, params string[] entries)
    {
        return $"<p class=\"tituloSessao\">{year}</p><div class=\"indentacaoNormal\">{string.Concat(entries)}</div>";
    }

    private static string Page(params string[] sections)
    {
        return "<html><body><div class=\"indentacaoConteudo\">" + string.Concat(sections) + "</div></body></html>";
    }

    private static DfeListing ParseOne(string title, string description = "Nota técnica de adequação dos leiautes do CT-e", int minimumYear = 2024)
    {
        return CtePortalListingParser.ParseListing(Page(Section("2026", Entry(title, description))), BaseUri, minimumYear);
    }

    [Fact]
    public void ParseListing_Fixture_CountsEntriesByOutcome()
    {
        var listing = CtePortalListingParser.ParseListing(LoadFixture(), BaseUri, 2024);

        Assert.True(listing.HasListingContainer);
        Assert.Equal((61, 23, 0, 0), (listing.EntryCount, listing.ExcludedByTypeCount, listing.DuplicateCount, listing.SkippedCount));
        Assert.Equal(38, listing.Publications.Count);
        Assert.All(listing.Publications, p => Assert.Equal("CTE", p.CategoryCode));
        Assert.Equal(listing.Publications.Count, listing.Publications.Select(p => (p.Number, p.Version)).Distinct().Count());
    }

    [Fact]
    public void ParseListing_Fixture_ExtractsKnownEntries()
    {
        var items = CtePortalListingParser.Parse(LoadFixture(), BaseUri, 2024);

        var simples = Assert.Single(items, p => p.Number == "2026.005" && p.Version == "1.00");
        Assert.Equal(new DateOnly(2026, 10, 30), simples.PublishedOn);
        Assert.Equal("Atualizações para o Simples Nacional no CT-e.", simples.Title);
        Assert.Equal(new Uri("https://www.cte.fazenda.gov.br/portal/exibirArquivo.aspx?conteudo=AtaVevRXCIQ="), simples.PdfUrl);

        Assert.Single(items, p => p.Number == "2026.004" && p.Version == "1.01");
        Assert.Single(items, p => p.Number == "2026.004" && p.Version == "1.00");
        Assert.Single(items, p => p.Number == "2025.001" && p.Version == "1.14b");
        Assert.Single(items, p => p.Number == "NTC 2025.001" && p.Version is null);
        Assert.Single(items, p => p.Number == "NTC 2024.001" && p.Version == "1.10");
        Assert.Single(items, p => p.Number == "2024.001" && p.Version == "1.00");
    }

    [Fact]
    public void ParseListing_Fixture_ExcludesOtherDocumentTypes()
    {
        var items = CtePortalListingParser.Parse(LoadFixture(), BaseUri, 2024);

        Assert.DoesNotContain(items, p => p.Title.Contains("BP-e", StringComparison.Ordinal) && !p.Title.Contains("CT-e", StringComparison.Ordinal));
        Assert.DoesNotContain(items, p => p.Title.Contains("MDF-e", StringComparison.Ordinal) && !p.Title.Contains("CT-e", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Nota Técnica CT-e 2026.004 v.1.00 - Publicada em 01/10/2026", "2026.004", "1.00")]
    [InlineData("Nota Técnica 2026.005_v1.00 - Publicada em 01/10/2026", "2026.005", "1.00")]
    [InlineData("Nota Técnica 2026.004 v1.01 - Publicada em 01/10/2026", "2026.004", "1.01")]
    [InlineData("Nota_Tecnica CT-e 2026_002 -RTC_v1.00 - Publicada em 01/10/2026", "2026.002", "1.00")]
    [InlineData("Nota Técnica CTe - Nota_Técnica_2025_001 - RTC_v1.08a - Publicada em 01/10/2026", "2025.001", "1.08a")]
    [InlineData("Nota Técnica CT-e - Nota_Técnica_2026_001 - RTC_v1.14 - Publicada em 01/10/2026", "2026.001", "1.14")]
    [InlineData("Nota Técnica 2024.001 - v.1.04 - Publicada em 01/10/2026", "2024.001", "1.04")]
    [InlineData("Nota Técnica 2024.002 - v.1.4 - Publicada em 01/10/2026", "2024.002", "1.4")]
    [InlineData("Nota Técnica 2024.003 - V.2.0B - Publicada em 01/10/2026", "2024.003", "2.00b")]
    [InlineData("Nota Técnica 2023.001 v.1.01 (Publicada em 01/10/2026)", "2023.001", "1.01")]
    public void ParseListing_TitleFormats_AreNormalized(string title, string number, string version)
    {
        var item = Assert.Single(ParseOne(title).Publications);

        Assert.Equal(number, item.Number);
        Assert.Equal(version, item.Version);
        Assert.Equal("CTE", item.CategoryCode);
        Assert.Equal(new DateOnly(2026, 10, 1), item.PublishedOn);
    }

    // Datas e números soltos ("v 2026-01") nunca viram versão: o major tem 1 ou 2 dígitos
    [Theory]
    [InlineData("Nota Técnica 2026.009 - atualizada v 2026-01 - Publicada em 01/10/2026")]
    [InlineData("Nota Técnica 2026.009 - rev 2026-10 - Publicada em 01/10/2026")]
    public void ParseListing_DatesInTitle_DoNotBecomeVersions(string title)
    {
        Assert.Null(Assert.Single(ParseOne(title).Publications).Version);
    }

    [Fact]
    public void ParseListing_VersionMarkerWithYearLikeMajor_IsSkipped()
    {
        Assert.Empty(ParseOne("Nota Técnica 2026.009 v2026-01 - Publicada em 01/10/2026").Publications);
    }

    [Fact]
    public void ParseListing_TwoDigitYearDate_IsAccepted()
    {
        var item = Assert.Single(ParseOne("DFe - Nota Técnica 2024.001.v.1.10 - IBS/CBS - Publicada em 11/12/24", "Nota técnica conjunta para CTe, BPe, NF3e e NFCom").Publications);

        Assert.Equal("NTC 2024.001", item.Number);
        Assert.Equal("1.10", item.Version);
        Assert.Equal(new DateOnly(2024, 12, 11), item.PublishedOn);
    }

    [Theory]
    [InlineData("Nota Técnica BP-e 2026.004 v.1.00 - Publicada em 01/10/2026")]
    [InlineData("Nota Técnica BPe - Nota_Técnica_2025_001 - RTC_v1.14 - Publicada em 01/10/2026")]
    [InlineData("Nota Técnica BP-e TA - Nota_Técnica_2025_002 - RTC_v2.00 - Publicada em 01/10/2026")]
    [InlineData("Nota Técnica MDF-e 2026.001 v.1.00 - Publicada em 01/10/2026")]
    [InlineData("Nota Técnica MDF-e - Nota_Técnica_2025_001 - v1.03 - Publicada em 01/10/2026")]
    public void ParseListing_OtherDocumentTypes_AreExcludedNotSkipped(string title)
    {
        var listing = ParseOne(title, "Nota técnica de adequação dos leiautes");

        Assert.Empty(listing.Publications);
        Assert.Equal(1, listing.EntryCount);
        Assert.Equal(1, listing.ExcludedByTypeCount);
        Assert.Equal(0, listing.SkippedCount);
    }

    [Fact]
    public void ParseListing_UntypedTitle_UsesDescriptionToTellBpeFromCte()
    {
        var html = Page(Section(
            "2026",
            Entry("Nota Técnica 2026.005_v1.00 - Publicada em 30/10/2026", "Atualizações para o Simples Nacional no BP-e.", "bpe.pdf"),
            Entry("Nota Técnica 2026.005_v1.00 - Publicada em 30/10/2026", "Atualizações para o Simples Nacional no CT-e.", "cte.pdf")));

        var listing = CtePortalListingParser.ParseListing(html, BaseUri, 2024);

        var item = Assert.Single(listing.Publications);
        Assert.Equal(new Uri(BaseUri, "cte.pdf"), item.PdfUrl);
        Assert.Equal(1, listing.ExcludedByTypeCount);
        Assert.Equal(0, listing.DuplicateCount);
    }

    [Fact]
    public void ParseListing_UnrecognizedTitle_CountsAsSkipped()
    {
        var listing = CtePortalListingParser.ParseListing(
            Page(Section("2026", Entry("Documento qualquer", "CT-e"), Entry("Nota Técnica CT-e 2026.004 v.1.00 - Publicada em 01/10/2026"))),
            BaseUri,
            2024);

        Assert.Single(listing.Publications);
        Assert.Equal(2, listing.EntryCount);
        Assert.Equal(1, listing.SkippedCount);
    }

    [Fact]
    public void ParseListing_VersionMarkerWithoutReadableVersion_IsSkipped()
    {
        var listing = ParseOne("Nota Técnica CT-e 2026.004 versão final - Publicada em 01/10/2026");

        Assert.Empty(listing.Publications);
        Assert.Equal(1, listing.SkippedCount);
    }

    [Fact]
    public void ParseListing_MinimumYear_FiltersOlderSections()
    {
        var html = Page(
            Section("2025", Entry("Nota Técnica CT-e 2025.001 v.1.00 - Publicada em 01/10/2025")),
            Section("2023", Entry("Nota Técnica 2023.001 v.1.00 - Publicada em 01/10/2023")));

        Assert.Equal(["2025.001"], CtePortalListingParser.Parse(html, BaseUri, 2024).Select(p => p.Number));
        Assert.Equal(["2025.001", "2023.001"], CtePortalListingParser.Parse(html, BaseUri, 2020).Select(p => p.Number));
        Assert.Empty(CtePortalListingParser.Parse(html, BaseUri, 2027));
    }

    [Fact]
    public void ParseListing_MinimumYear_FixtureGrowsWithOlderYears()
    {
        var recent = CtePortalListingParser.Parse(LoadFixture(), BaseUri, 2024);
        var older = CtePortalListingParser.Parse(LoadFixture(), BaseUri, 2023);

        Assert.True(older.Count > recent.Count);
    }

    [Fact]
    public void ParseListing_DuplicateNumberAndVersion_KeepsFirst()
    {
        var html = Page(Section(
            "2026",
            Entry("Nota Técnica CT-e 2026.004 v.1.00 - Publicada em 01/10/2026", href: "first.pdf"),
            Entry("Nota Técnica CT-e 2026.004 v.1.00 - Publicada em 01/10/2026", href: "second.pdf")));

        var listing = CtePortalListingParser.ParseListing(html, BaseUri, 2024);

        var item = Assert.Single(listing.Publications);
        Assert.Equal(new Uri(BaseUri, "first.pdf"), item.PdfUrl);
        Assert.Equal(1, listing.DuplicateCount);
        Assert.Equal(0, listing.SkippedCount);
    }

    [Fact]
    public void ParseListing_EntryWithoutLink_IsSkipped()
    {
        var html = Page("<p class=\"tituloSessao\">2026</p><p><span class=\"tituloConteudo\">Nota Técnica CT-e 2026.004 v.1.00 - Publicada em 01/10/2026</span></p>");

        var listing = CtePortalListingParser.ParseListing(html, BaseUri, 2024);

        Assert.Empty(listing.Publications);
        Assert.Equal(1, listing.SkippedCount);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("<html><body>Serviço indisponível</body></html>")]
    [InlineData("não é html <<<")]
    public void ParseListing_Garbage_ReturnsEmpty(string? html)
    {
        var listing = CtePortalListingParser.ParseListing(html, BaseUri, 2024);

        Assert.False(listing.HasListingContainer);
        Assert.Equal(0, listing.EntryCount);
        Assert.Empty(listing.Publications);
    }

    [Fact]
    public void ParseListing_ContainerWithoutYearSections_Throws()
    {
        var html = "<html><body><div class=\"indentacaoConteudo\"><p class=\"tituloSessao\">Documentos vigentes</p>" + Entry("Nota Técnica CT-e 2026.004 v.1.00 - Publicada em 01/10/2026") + "</div></body></html>";

        Assert.Throws<InvalidDataException>(() => CtePortalListingParser.ParseListing(html, BaseUri, 2024));
    }

    [Fact]
    public void ParseListing_NullBaseUri_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => CtePortalListingParser.ParseListing("<p/>", null!, 2024));
    }

    [Fact]
    public void ParseListing_TypeInsideWord_IsNotMistakenForCte()
    {
        // "caracteres" contém "cte" mas não é o tipo: sem pista real, é ambígua (assume CT-e), não MDF-e
        var listing = ParseOne("Nota Técnica 2026.007 v.1.00 - Publicada em 01/10/2026", "Ajuste no limite de caracteres do campo");

        Assert.Equal(1, listing.AmbiguousCount);
        Assert.Single(listing.Publications);
        Assert.Equal(0, listing.ExcludedByTypeCount);
    }

    [Fact]
    public void ParseListing_MdfeDescriptionWithCaracteres_IsExcluded()
    {
        var listing = ParseOne("Nota Técnica 2026.008 v.1.00 - Publicada em 01/10/2026", "Limite de caracteres no MDF-e");

        Assert.Equal((1, 0), (listing.ExcludedByTypeCount, listing.AmbiguousCount));
        Assert.Empty(listing.Publications);
    }

    [Fact]
    public void ParseListing_TypelessJointNote_IsCteAndNotAmbiguous()
    {
        var listing = CtePortalListingParser.ParseListing(
            Page(Section("2025", Entry("Nota Técnica Conjunta 2025.001 - Publicada em 08/05/2025", "CNPJ alfanumérico"))), BaseUri, 2024);

        Assert.Equal("NTC 2025.001", Assert.Single(listing.Publications).Number);
        Assert.Equal(0, listing.AmbiguousCount);
    }

    [Fact]
    public void ParseListing_NoTypeClue_IsAmbiguousButKeptAsCte()
    {
        var listing = ParseOne("Nota Técnica 2026.009 v.1.00 - Publicada em 01/10/2026", "Atualização de regras");

        Assert.Equal(1, listing.AmbiguousCount);
        Assert.Equal("CTE", Assert.Single(listing.Publications).CategoryCode);
    }
}
