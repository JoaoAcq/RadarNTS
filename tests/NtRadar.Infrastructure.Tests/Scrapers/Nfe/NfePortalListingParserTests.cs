using NtRadar.Application.Features.Collection;
using NtRadar.Infrastructure.Scrapers.Nfe;

namespace NtRadar.Infrastructure.Tests.Scrapers.Nfe;

public sealed class NfePortalListingParserTests
{
    private static readonly Uri BaseUri = new("https://www.nfe.fazenda.gov.br/portal/");

    // Fixture real da listagem (bloco de conteúdo da página), salva em UTF-8
    private static string LoadFixture()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Scrapers", "Fixtures", "nfe-notas-tecnicas.html");
        return File.ReadAllText(path);
    }

    private static CollectedPublication Single(IReadOnlyList<CollectedPublication> items, string number, string? version)
    {
        return Assert.Single(items, p => p.Number == number && p.Version == version);
    }

    private static string Entry(string title, string href = "exibirArquivo.aspx?conteudo=abc=", string description = "Descrição")
    {
        return $"<p><a target=\"_blank\" href=\"{href}\"><span class=\"tituloConteudo\">{title}</span></a><br />{description}<br /></p>";
    }

    private static string Listing(params string[] entries)
    {
        return "<html><body><div class=\"indentacaoConteudo\"><p class=\"tituloSessao\">Documentos vigentes</p><div class=\"indentacaoNormal\">"
            + string.Concat(entries)
            + "</div></div></body></html>";
    }

    private static string LoadFullFixture()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Scrapers", "Fixtures", "nfe-notas-tecnicas-completa.html");
        return File.ReadAllText(path);
    }

    private static string Wrap(string content)
    {
        return "<div class=\"indentacaoConteudo\">" + content + "</div>";
    }

    private static string Section(string title)
    {
        return "<p class=\"tituloSessao\">" + title + "</p>";
    }

    [Fact]
    public void ParseListing_FullFixture_ReadsOnlyCurrentDocumentsSection()
    {
        var listing = NfePortalListingParser.ParseListing(LoadFullFixture(), BaseUri);

        // A página tem 326 itens no total: só os 109 da seção "Documentos vigentes" são lidos
        Assert.True(listing.HasListingContainer);
        Assert.Equal(109, listing.EntryCount);
        Assert.Equal(109, listing.Publications.Count);
    }

    [Fact]
    public void Parse_FullFixture_ExcludesEntriesOfTheNonCurrentSection()
    {
        var all = NfePortalListingParser.Parse(LoadFullFixture(), BaseUri);

        // 2026.007 v.1.10 só aparece em "não vigentes"; a versão vigente é a 1.11
        Assert.DoesNotContain(all, p => p.Number == "2026.007" && p.Version == "1.10");
        Assert.Contains(all, p => p.Number == "2026.007" && p.Version == "1.11");
    }

    [Fact]
    public void Parse_HtmlWithBothSections_IgnoresNonCurrentEntries()
    {
        var html = Wrap(
            Section("Documentos vigentes")
            + Entry("Nota Técnica 2026.001 v.1.00 - Publicada em 01/01/2026")
            + Section("Documentos não vigentes")
            + Entry("Nota Técnica 2020.001 v.1.00 - Publicada em 01/01/2020"));

        var single = Assert.Single(NfePortalListingParser.Parse(html, BaseUri));

        Assert.Equal("2026.001", single.Number);
    }

    [Theory]
    [InlineData("DOCUMENTOS VIGENTES")]
    [InlineData("  Documentos   Vigentes ")]
    public void Parse_CurrentSectionHeader_IsCaseAndSpaceTolerant(string header)
    {
        var html = Wrap(Section(header) + Entry("Nota Técnica 2026.001 v.1.00 - Publicada em 01/01/2026"));

        Assert.Single(NfePortalListingParser.Parse(html, BaseUri));
    }

    [Fact]
    public void Parse_AccentlessNonCurrentHeader_EndsTheCurrentSection()
    {
        var html = Wrap(
            Section("Documentos vigentes")
            + Entry("Nota Técnica 2026.001 v.1.00 - Publicada em 01/01/2026")
            + Section("Documentos nao vigentes")
            + Entry("Nota Técnica 2020.001 v.1.00 - Publicada em 01/01/2020"));

        Assert.Single(NfePortalListingParser.Parse(html, BaseUri));
    }

    [Fact]
    public void Parse_MissingCurrentSectionHeader_ThrowsInvalidDataException()
    {
        var html = Wrap(Entry("Nota Técnica 2026.001 v.1.00 - Publicada em 01/01/2026"));

        Assert.Throws<InvalidDataException>(() => NfePortalListingParser.Parse(html, BaseUri));
    }

    [Fact]
    public void Parse_OnlyNonCurrentSectionPresent_ThrowsInvalidDataException()
    {
        var html = Wrap(Section("Documentos não vigentes") + Entry("Nota Técnica 2020.001 v.1.00 - Publicada em 01/01/2020"));

        Assert.Throws<InvalidDataException>(() => NfePortalListingParser.Parse(html, BaseUri));
    }

    [Theory]
    [InlineData("Nota Técnica NT2023.002_v1.02 - Publicada em 27/10/2026", "2023.002", "1.02")]
    [InlineData("Nota Técnica NFC-e 2014.003 - v.1.02 - Publicada em 12/01/2015", "NFCE 2014.003", "1.02")]
    [InlineData("Nota Técnica NFC-e 2014.001 - Publicada em 20/08/2014", "NFCE 2014.001", null)]
    [InlineData("Nota Técnica 2026.003 v.1.0 - Publicada em 01/10/2026", "2026.003", "1.00")]
    [InlineData("Nota Técnica 2026.003 v-1.02 - Publicada em 01/10/2026", "2026.003", "1.02")]
    [InlineData("Nota Técnica 2026.003 v1-02B - Publicada em 01/10/2026", "2026.003", "1.02b")]
    [InlineData("Nota Técnica 2026.003 V.2.0 - Publicada em 01/10/2026", "2026.003", "2.00")]
    public void Parse_TitleVariants_AreRecognized(string title, string number, string? version)
    {
        var item = Assert.Single(NfePortalListingParser.Parse(Listing(Entry(title)), BaseUri));

        Assert.Equal(number, item.Number);
        Assert.Equal(version, item.Version);
    }

    [Fact]
    public void Fixture_IsReadWithCorrectAccents()
    {
        var html = LoadFixture();

        Assert.Contains("Nota Técnica 2026.007", html);
    }

    [Fact]
    public void Parse_Fixture_ReturnsAll33Entries()
    {
        var result = NfePortalListingParser.Parse(LoadFixture(), BaseUri);

        Assert.Equal(33, result.Count);
        Assert.All(result, p => Assert.Equal("NFE", p.CategoryCode));
        Assert.All(result, p => Assert.Equal("https", p.PdfUrl.Scheme));
        Assert.All(result, p => Assert.False(string.IsNullOrWhiteSpace(p.Title)));
    }

    [Fact]
    public void ParseListing_Fixture_ReportsContainerAndEntryCount()
    {
        var listing = NfePortalListingParser.ParseListing(LoadFixture(), BaseUri);

        Assert.True(listing.HasListingContainer);
        Assert.Equal(33, listing.EntryCount);
        Assert.Equal(33, listing.Publications.Count);
    }

    [Fact]
    public void Parse_Fixture_SimpleVersionFormat()
    {
        // "Nota Técnica 2026.007 v.1.10 - Publicada em 01/10/2026"
        var result = NfePortalListingParser.Parse(LoadFixture(), BaseUri);

        var item = Single(result, "2026.007", "1.10");
        Assert.Equal(new DateOnly(2026, 10, 1), item.PublishedOn);
        Assert.Equal(new Uri("https://www.nfe.fazenda.gov.br/portal/exibirArquivo.aspx?conteudo=fpJlwzhffcQ="), item.PdfUrl);
        Assert.StartsWith("Regras de validação", item.Title);
    }

    [Fact]
    public void Parse_Fixture_DashBeforeVersionFormat()
    {
        // "Nota Técnica 2021.003 - v.1.50 - Publicada em 25/09/2026"
        var result = NfePortalListingParser.Parse(LoadFixture(), BaseUri);

        var item = Single(result, "2021.003", "1.50");
        Assert.Equal(new DateOnly(2026, 9, 25), item.PublishedOn);
    }

    [Fact]
    public void Parse_Fixture_VersionWithLetterSuffix()
    {
        // "Nota Técnica 2026.001 v.1.02b - Publicada em 31/07/2026"
        var result = NfePortalListingParser.Parse(LoadFixture(), BaseUri);

        var item = Single(result, "2026.001", "1.02b");
        Assert.Equal(new DateOnly(2026, 7, 31), item.PublishedOn);
    }

    [Fact]
    public void Parse_Fixture_DotAfterNumberAndCorrectedSuffix()
    {
        // "Nota Técnica 2025.001. v.1.03 - Corrigido - Publicada em 29/09/2025"
        var result = NfePortalListingParser.Parse(LoadFixture(), BaseUri);

        var item = Single(result, "2025.001", "1.03");
        Assert.Equal(new DateOnly(2025, 9, 29), item.PublishedOn);
    }

    [Fact]
    public void Parse_Fixture_VersionGluedToNumber()
    {
        // "Nota Técnica 2019.001.v.1.70 - Publicada em 18/08/2025"
        var result = NfePortalListingParser.Parse(LoadFixture(), BaseUri);

        var item = Single(result, "2019.001", "1.70");
        Assert.Equal(new DateOnly(2025, 8, 18), item.PublishedOn);
    }

    [Fact]
    public void Parse_Fixture_JointNoteWithoutVersion()
    {
        // "Nota Técnica Conjunta 2025.001 - Publicada em 08/05/2025"
        var result = NfePortalListingParser.Parse(LoadFixture(), BaseUri);

        // Nota conjunta recebe o prefixo "NTC " para não colidir com a NT 2025.001 regular
        var item = Single(result, "NTC 2025.001", null);
        Assert.Equal(new DateOnly(2025, 5, 8), item.PublishedOn);
        Assert.Single(result, p => p.Number == "2025.001");
    }

    [Fact]
    public void Parse_Fixture_NumberVersionPairsAreDistinct()
    {
        var result = NfePortalListingParser.Parse(LoadFixture(), BaseUri);

        var pairs = result.Select(p => (p.Number, p.Version)).ToList();
        Assert.Equal(pairs.Count, pairs.Distinct().Count());
    }

    [Theory]
    [InlineData("Nota Técnica 2026.007 v.1 - Publicada em 01/10/2026")]
    [InlineData("Nota Técnica 2026.007 v. - Publicada em 01/10/2026")]
    [InlineData("Nota Técnica 2026.007 versão 1.10 - Publicada em 01/10/2026")]
    [InlineData("Nota Técnica 2026.007 - Corrigido v.x - Publicada em 01/10/2026")]
    public void Parse_VersionMarkerWithoutReadableVersion_IsSkipped(string title)
    {
        var html = Listing(Entry(title));

        var listing = NfePortalListingParser.ParseListing(html, BaseUri);

        Assert.Equal(1, listing.EntryCount);
        Assert.Empty(listing.Publications);
    }

    // Datas e números soltos no título ("v 2026-01", "01-10-2026") nunca viram versão (T-701, revisão)
    [Theory]
    [InlineData("Nota Técnica 2026.008 - atualizada v 2026-01 - Publicada em 01/10/2026")]
    [InlineData("Nota Técnica 2026.008 - 2026-10 - Publicada em 01/10/2026")]
    public void Parse_DatesInTitle_DoNotBecomeVersions(string title)
    {
        var html = Listing(Entry(title));

        var listing = NfePortalListingParser.ParseListing(html, BaseUri);

        Assert.Null(Assert.Single(listing.Publications).Version);
    }

    [Fact]
    public void Parse_DescriptionStopsAtNextLink()
    {
        var html = Listing(
            "<p><a href=\"a.pdf\"><span class=\"tituloConteudo\">Nota Técnica 2026.007 v.1.10 - Publicada em 01/10/2026</span></a><br />Primeira descrição<br />"
            + "<a href=\"b.pdf\">Anexo</a> texto do anexo<br /></p>");

        var item = Assert.Single(NfePortalListingParser.Parse(html, BaseUri));

        Assert.Equal("Primeira descrição", item.Title);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("<<<garbage>>> not html at all &&& </div></p>")]
    [InlineData("<html><body><p>Nada aqui</p></body></html>")]
    public void Parse_GarbageHtml_ReturnsEmptyList(string html)
    {
        var result = NfePortalListingParser.Parse(html, BaseUri);

        Assert.Empty(result);
    }

    [Fact]
    public void Parse_NullHtml_ReturnsEmptyList()
    {
        var result = NfePortalListingParser.Parse(null, BaseUri);

        Assert.Empty(result);
    }

    [Fact]
    public void ParseListing_GarbageHtml_HasNoContainer()
    {
        var listing = NfePortalListingParser.ParseListing("<html><body>Erro</body></html>", BaseUri);

        Assert.False(listing.HasListingContainer);
        Assert.Equal(0, listing.EntryCount);
    }

    [Fact]
    public void Parse_UnparseableEntries_AreSkipped()
    {
        var html = Listing(
            Entry("Nota Técnica 2026.007 v.1.10 - Publicada em 01/10/2026"),
            Entry("Manual de Orientação do Contribuinte"),
            Entry("Nota Técnica 2026.008 v.1.00 - Publicada em 31/02/2026"),
            Entry("Nota Técnica 2026.009 v.1.00 - Publicada em 01/10/2026", href: ""),
            "<p><span class=\"tituloConteudo\">Nota Técnica 2026.011 v.1.00 - Publicada em 01/10/2026</span></p>");

        var listing = NfePortalListingParser.ParseListing(html, BaseUri);

        Assert.Equal(5, listing.EntryCount);
        var item = Assert.Single(listing.Publications);
        Assert.Equal("2026.007", item.Number);
    }

    [Fact]
    public void Parse_AbsoluteHref_IsKept()
    {
        var html = Listing(Entry("Nota Técnica 2026.007 v.1.10 - Publicada em 01/10/2026", href: "https://example.org/nt.pdf"));

        var item = Assert.Single(NfePortalListingParser.Parse(html, BaseUri));

        Assert.Equal(new Uri("https://example.org/nt.pdf"), item.PdfUrl);
    }

    [Fact]
    public void Parse_EmptyDescription_FallsBackToEntryTitle()
    {
        var html = Listing(Entry("Nota Técnica 2026.007 v.1.10 - Publicada em 01/10/2026 ", description: " "));

        var item = Assert.Single(NfePortalListingParser.Parse(html, BaseUri));

        Assert.Equal("Nota Técnica 2026.007 v.1.10 - Publicada em 01/10/2026", item.Title);
    }

    [Fact]
    public void Parse_DescriptionWhitespaceAndNbsp_AreNormalized()
    {
        var html = Listing(Entry("Nota Técnica 2026.007 v.1.10 - Publicada em 01/10/2026", description: "  Reforma  Tributária -&nbsp;RTC\n "));

        var item = Assert.Single(NfePortalListingParser.Parse(html, BaseUri));

        Assert.Equal("Reforma Tributária - RTC", item.Title);
    }
}
