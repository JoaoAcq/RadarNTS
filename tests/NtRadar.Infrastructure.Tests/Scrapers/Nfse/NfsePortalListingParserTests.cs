using NtRadar.Application.Features.Collection;
using NtRadar.Infrastructure.Scrapers.Nfse;

namespace NtRadar.Infrastructure.Tests.Scrapers.Nfse;

public sealed class NfsePortalListingParserTests
{
    private static readonly Uri PageUri = new("https://www.gov.br/nfse/pt-br/biblioteca/documentacao-tecnica/rtc/folder_summary_view");

    private const string Base = "https://www.gov.br/nfse/pt-br/biblioteca/documentacao-tecnica/rtc/";

    // Fixtures reais (folder_summary_view do Plone, salvas em UTF-8)
    private static string LoadFixture(string name)
    {
        return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Scrapers", "Fixtures", name));
    }

    private static string Article(string title, string slug, string type = "File", string lastModified = "01/10/2026 15h30", string? description = null)
    {
        var body = description is null ? string.Empty : $"<p class=\"tileBody\"><span class=\"description\">{description}</span></p>";
        return $"<article class=\"tileItem visualIEFloatFix\"><h2 class=\"tileHeadline\"><a class=\"summary url\" href=\"{Base}{slug}/view\" title=\"{type}\">{title}</a></h2>"
            + $"<span class=\"documentByLine\"> &#8226; &Uacute;ltima modifica&ccedil;&atilde;o {lastModified} </span>{body}</article>";
    }

    private static string Page(params string[] articles)
    {
        return "<html><body><div id=\"content-core\">" + string.Concat(articles) + "</div></body></html>";
    }

    private static NfseListing Parse(string? html, int minimumYear = 2024)
    {
        return NfsePortalListingParser.Parse(html, PageUri, minimumYear);
    }

    private static CollectedPublication Single(params string[] articles)
    {
        return Assert.Single(Parse(Page(articles)).Publications);
    }

    [Fact]
    public void Fixture_RtcFirstPage_CountsNotesAndAnnexes()
    {
        var listing = Parse(LoadFixture("nfse-rtc-summary.html"));

        Assert.True(listing.HasListingContainer);
        Assert.Equal((20, 12, 0, 0), (listing.EntryCount, listing.ExcludedByTypeCount, listing.DuplicateCount, listing.SkippedCount));
        Assert.Equal(8, listing.Publications.Count);
        Assert.All(listing.Publications, p => Assert.Equal("NFSE", p.CategoryCode));
        Assert.All(listing.Publications, p => Assert.EndsWith("/@@download/file", p.PdfUrl.AbsoluteUri));
    }

    [Fact]
    public void Fixture_RtcFirstPage_ExtractsEachTitleFormat()
    {
        var publications = Parse(LoadFixture("nfse-rtc-summary.html")).Publications;

        // Título "Nota Técnica SE/CGNFS-e nº 007, de 7 de fevereiro de 2026" (com descrição); versão vem do nome do arquivo (v1-0)
        var nt007 = Assert.Single(publications, p => p.Number == "CGNFSE 007");
        Assert.Equal("1.00", nt007.Version);
        Assert.Equal(new DateOnly(2026, 2, 7), nt007.PublishedOn);
        Assert.Equal("Nota Técnica SE/CGNFS-e nº 007, de 7 de fevereiro de 2026", nt007.Title);
        Assert.Equal(new Uri(Base + "nt-007-se-cgnfse-v1-0.pdf/@@download/file"), nt007.PdfUrl);

        // Título que é o nome do arquivo: "Nota-Técnica-009-SE-CGNFS-e-v-1.01.pdf"; sem data no nome: usa a última modificação
        var nt009 = Assert.Single(publications, p => p.Number == "CGNFSE 009");
        Assert.Equal("1.01", nt009.Version);
        Assert.Equal(new DateOnly(2026, 10, 1), nt009.PublishedOn);
        Assert.Equal(new Uri(Base + "nota-tecnica-009-se-cgnfs-e-v-1-01.pdf/@@download/file"), nt009.PdfUrl);

        // "nt-008-se-cgnfse-danfse-20260714-v1-02.pdf": versão "v1-02" e data do nome do arquivo (yyyymmdd)
        var nt008v102 = Assert.Single(publications, p => p is { Number: "CGNFSE 008", Version: "1.02" });
        Assert.Equal(new DateOnly(2026, 7, 14), nt008v102.PublishedOn);

        // Mesma NT 008, outro arquivo, título com data por extenso e sem versão
        var nt008 = Assert.Single(publications, p => p is { Number: "CGNFSE 008", Version: null });
        Assert.Equal(new DateOnly(2026, 5, 5), nt008.PublishedOn);

        // Dia com zero à esquerda: "04 de julho de 2025"
        var nt003 = Assert.Single(publications, p => p.Number == "CGNFSE 003");
        Assert.Null(nt003.Version);
        Assert.Equal(new DateOnly(2025, 7, 4), nt003.PublishedOn);
    }

    [Fact]
    public void Fixture_RtcSecondPage_ReadsNoteWithoutExtensionAndNtTitle()
    {
        var listing = Parse(LoadFixture("nfse-rtc-summary-p2.html"));

        Assert.Equal((7, 4, 0, 0), (listing.EntryCount, listing.ExcludedByTypeCount, listing.DuplicateCount, listing.SkippedCount));
        Assert.Equal(["CGNFSE 001", "CGNFSE 002", "CGNFSE 009"], listing.Publications.Select(p => p.Number).Order().ToArray());

        // Item File sem extensão na URL: o download continua sendo /@@download/file
        var nt002 = Assert.Single(listing.Publications, p => p.Number == "CGNFSE 002");
        Assert.Equal(new DateOnly(2025, 2, 28), nt002.PublishedOn);
        Assert.Equal(new Uri(Base + "nota-tecnica-se-cgnfs-e-no-002-de-28-de-fevereiro-de-2025/@@download/file"), nt002.PdfUrl);

        // "NT 009- SE-CGNFSe - V1.0"
        var nt009 = Assert.Single(listing.Publications, p => p.Number == "CGNFSE 009");
        Assert.Equal("1.00", nt009.Version);
    }

    [Fact]
    public void Fixture_ProducaoRestrita_KeepsNoteAndExcludesGuidesAndAnnexes()
    {
        var listing = Parse(LoadFixture("nfse-producao-restrita-summary.html"));

        Assert.Equal((9, 8, 0, 0), (listing.EntryCount, listing.ExcludedByTypeCount, listing.DuplicateCount, listing.SkippedCount));
        var note = Assert.Single(listing.Publications);
        Assert.Equal("CGNFSE 004", note.Number);
        Assert.Equal("2.00", note.Version);
        Assert.Equal(new DateOnly(2025, 12, 10), note.PublishedOn);
    }

    [Fact]
    public void Fixture_NfseVia_KeepsTwoNotesAndExcludesTheFolderPage()
    {
        var listing = Parse(LoadFixture("nfse-via-summary.html"));

        Assert.Equal((3, 1, 0, 0), (listing.EntryCount, listing.ExcludedByTypeCount, listing.DuplicateCount, listing.SkippedCount));
        Assert.Equal(["CGNFSE 006", "CGNFSE 010"], listing.Publications.Select(p => p.Number).Order().ToArray());
        var nt006 = Assert.Single(listing.Publications, p => p.Number == "CGNFSE 006");
        Assert.Equal("1.00", nt006.Version);

        // Sem data no título nem no nome: última modificação (02/10/2026)
        Assert.Equal(new DateOnly(2026, 10, 2), nt006.PublishedOn);
    }

    [Fact]
    public void ReadPage_Fixture_FollowsPaginationLink()
    {
        var first = NfsePortalListingParser.ReadPage(LoadFixture("nfse-rtc-summary.html"), PageUri);
        var second = NfsePortalListingParser.ReadPage(LoadFixture("nfse-rtc-summary-p2.html"), PageUri);

        Assert.Equal(20, first.Items.Count);
        Assert.Equal(new Uri("https://www.gov.br/nfse/pt-br/biblioteca/documentacao-tecnica/rtc/folder_summary_view?b_start:int=20"), first.NextPage);
        Assert.Null(second.NextPage);
    }

    [Fact]
    public void ReadPage_ReadsKindDescriptionAndLastModified()
    {
        var page = NfsePortalListingParser.ReadPage(
            Page(Article("Nota Técnica SE/CGNFS-e nº 007, de 7 de fevereiro de 2026", "nt-007.pdf", description: "Disp&otilde;e sobre o layout", lastModified: "07/02/2026 09h30")),
            PageUri);

        var item = Assert.Single(page.Items);
        Assert.Equal("File", item.Kind);
        Assert.Equal("Dispõe sobre o layout", item.Description);
        Assert.Equal(new DateOnly(2026, 2, 7), item.LastModified);
        Assert.Equal(new Uri(Base + "nt-007.pdf/view"), item.Url);
    }

    [Fact]
    public void DatePrecedence_TitleOverFilenameOverLastModified()
    {
        // Título com data vence o nome do arquivo (20260101) e a última modificação
        var byTitle = Single(Article("Nota Técnica SE/CGNFS-e nº 011, de 3 de março de 2026", "nt-011-20260101.pdf", lastModified: "09/09/2026 10h00"));
        Assert.Equal(new DateOnly(2026, 3, 3), byTitle.PublishedOn);

        // Sem data no título: data yyyymmdd do nome do arquivo
        var byFilename = Single(Article("NT 012 SE-CGNFSe", "nt-012-se-cgnfse-20260415.pdf", lastModified: "09/09/2026 10h00"));
        Assert.Equal(new DateOnly(2026, 4, 15), byFilename.PublishedOn);

        // Sem nenhuma das duas: última modificação
        var byModified = Single(Article("NT 013 SE-CGNFSe", "nt-013-se-cgnfse.pdf", lastModified: "09/09/2026 10h00"));
        Assert.Equal(new DateOnly(2026, 9, 9), byModified.PublishedOn);
    }

    [Fact]
    public void DatePrecedence_InvalidFilenameDateFallsBackToLastModified()
    {
        // 20261345 não é data válida
        var publication = Single(Article("NT 014 SE-CGNFSe", "nt-014-se-cgnfse-20261345.pdf", lastModified: "09/09/2026 10h00"));

        Assert.Equal(new DateOnly(2026, 9, 9), publication.PublishedOn);
    }

    [Theory]
    [InlineData("março", 3)]
    [InlineData("marco", 3)]
    [InlineData("JANEIRO", 1)]
    [InlineData("dezembro", 12)]
    public void TitleDate_PortugueseMonthNames(string month, int expected)
    {
        var publication = Single(Article($"Nota Técnica SE/CGNFS-e nº 020, de 2 de {month} de 2026", "nt-020.pdf", lastModified: "09/09/2026 10h00"));

        Assert.Equal(new DateOnly(2026, expected, 2), publication.PublishedOn);
    }

    [Theory]
    [InlineData("Nota-Técnica-009-SE-CGNFS-e-v-1.01.pdf", "x.pdf", "1.01")]
    [InlineData("NT 008 DANFSe v1-02", "x.pdf", "1.02")]
    [InlineData("Nota Técnica SE/CGNFS-e nº 004 versão 2.0, de 10 de dezembro de 2025", "x.pdf", "2.00")]
    [InlineData("Nota Técnica SE/CGNFS-e nº 006 - Leiaute - versão 1.00.pdf", "x.pdf", "1.00")]
    [InlineData("NT 009 SE-CGNFSe", "nt-009-se-cgnfse-v1-03.pdf", "1.03")]
    [InlineData("NT 009 SE-CGNFSe", "nt-009-se-cgnfse.pdf", null)]
    [InlineData("Nota Técnica SE/CGNFS-e nº 009, de 1 de outubro de 2026", "nt-009-se-cgnfse-20261001.pdf", null)]
    public void Version_FromTitleThenFilename(string title, string slug, string? expected)
    {
        var publication = Single(Article(title, slug));

        Assert.Equal(expected, publication.Version);
    }

    [Theory]
    [InlineData("Nota Técnica SE/CGNFS-e nº 007, de 7 de fevereiro de 2026", "x.pdf", "CGNFSE 007")]
    [InlineData("NT 9 SE-CGNFSe", "x.pdf", "CGNFSE 009")]
    [InlineData("Nota-Técnica-009-SE-CGNFS-e-v-1.01.pdf", "x.pdf", "CGNFSE 009")]
    [InlineData("nt-008-se-cgnfse-danfse-20260714-v1-02.pdf", "x.pdf", "CGNFSE 008")]
    [InlineData("Leiaute da NFS-e Via", "nt-010-se-cgnfse-leiaute.pdf", "CGNFSE 010")]
    public void Number_FromTitleThenFilename_UsesThreeDigits(string title, string slug, string expected)
    {
        var publication = Single(Article(title, slug));

        Assert.Equal(expected, publication.Number);
    }

    [Fact]
    public void Title_IsTheItemTitle()
    {
        var publication = Single(Article("NT 013 SE-CGNFSe", "nt-013.pdf", description: "Descrição longa"));

        Assert.Equal("NT 013 SE-CGNFSe", publication.Title);
    }

    [Theory]
    [InlineData("AnexoVI-LeiautesRN_RTC_IBSCBS-v1.04.01-NT009.xlsx", "anexovi-nt009.xlsx")]
    [InlineData("AnexoVII-IndOp_IBSCBS_V1.02.00", "anexovii-indop_ibscbs_v1-02-00.xlsx")]
    [InlineData("Esquemas XSD referentes à Nota Técnica SE/CGNFS-e nº 004", "pl_nfse_nt04_rtcv101-esquemas.zip")]
    [InlineData("Anexo I da NT 009", "anexo-i-nt-009.pdf")]
    [InlineData("NT 009 esquema", "nt-009-schema.xsd")]
    [InlineData("Guia para Utilização do MAN v1.00", "guia-man.pdf")]
    public void AnnexesAndOtherDocuments_AreExcludedByType(string title, string slug)
    {
        var listing = Parse(Page(Article(title, slug)));

        Assert.Empty(listing.Publications);
        Assert.Equal((1, 1, 0), (listing.EntryCount, listing.ExcludedByTypeCount, listing.SkippedCount));
    }

    [Fact]
    public void FolderOrPageWithoutNoteHint_IsExcludedByType()
    {
        var listing = Parse(Page(Article("RTC", "rtc", type: "Document"), Article("Subpasta", "sub", type: "Folder")));

        Assert.Empty(listing.Publications);
        Assert.Equal((2, 2, 0), (listing.EntryCount, listing.ExcludedByTypeCount, listing.SkippedCount));
    }

    [Fact]
    public void NoteLikeItemWithoutNumber_IsSkipped()
    {
        var listing = Parse(Page(Article("Nota Técnica SE/CGNFS-e sem número", "nota-sem-numero.pdf")));

        Assert.Empty(listing.Publications);
        Assert.Equal((1, 0, 1), (listing.EntryCount, listing.ExcludedByTypeCount, listing.SkippedCount));
    }

    [Fact]
    public void NoteLikeItemWithoutAnyDate_IsSkipped()
    {
        var html = Page("<article class=\"tileItem\"><h2 class=\"tileHeadline\">"
            + $"<a class=\"summary url\" href=\"{Base}nt-015.pdf/view\" title=\"File\">NT 015 SE-CGNFSe</a></h2></article>");

        var listing = Parse(html);

        Assert.Empty(listing.Publications);
        Assert.Equal(1, listing.SkippedCount);
    }

    [Fact]
    public void NotePage_WithoutFile_IsSkipped()
    {
        var listing = Parse(Page(Article("Nota Técnica SE/CGNFS-e nº 016, de 2 de março de 2026", "nota-016", type: "Document")));

        Assert.Empty(listing.Publications);
        Assert.Equal((1, 0, 0, 1), (listing.EntryCount, listing.ExcludedByTypeCount, listing.DuplicateCount, listing.SkippedCount));
    }

    [Fact]
    public void NotePage_ThatDuplicatesAFile_IsDuplicateNotSkipped()
    {
        var listing = Parse(Page(
            Article("Nota Técnica SE/CGNFS-e nº 016, de 2 de março de 2026", "nota-016", type: "Document"),
            Article("Nota Técnica SE/CGNFS-e nº 016, de 2 de março de 2026", "nt-016.pdf")));

        var publication = Assert.Single(listing.Publications);
        Assert.EndsWith("nt-016.pdf/@@download/file", publication.PdfUrl.AbsoluteUri);
        Assert.Equal((2, 1, 0), (listing.EntryCount, listing.DuplicateCount, listing.SkippedCount));
    }

    [Fact]
    public void Dedupe_SameNumberAndVersion_PrefersPdfFile()
    {
        var listing = Parse(Page(
            Article("NT 017 SE-CGNFSe v1.00", "nt-017-sem-extensao"),
            Article("NT 017 SE-CGNFSe v1.00", "nt-017.pdf")));

        var publication = Assert.Single(listing.Publications);
        Assert.EndsWith("nt-017.pdf/@@download/file", publication.PdfUrl.AbsoluteUri);
        Assert.Equal(1, listing.DuplicateCount);
    }

    [Fact]
    public void Dedupe_SameNumberAndVersion_KeepsFirstWhenBothArePdf()
    {
        var listing = Parse(Page(
            Article("NT 017 SE-CGNFSe v1.00", "primeiro.pdf"),
            Article("NT 017 SE-CGNFSe v1.00", "segundo.pdf")));

        var publication = Assert.Single(listing.Publications);
        Assert.EndsWith("primeiro.pdf/@@download/file", publication.PdfUrl.AbsoluteUri);
    }

    [Fact]
    public void Dedupe_NewerVersionOfSameNote_IsAnotherPublication()
    {
        var listing = Parse(Page(
            Article("NT 017 SE-CGNFSe v1.00", "nt-017-v1.pdf"),
            Article("NT 017 SE-CGNFSe v1.01", "nt-017-v1-01.pdf"),
            Article("NT 017 SE-CGNFSe", "nt-017-original.pdf")));

        Assert.Equal(3, listing.Publications.Count);
        Assert.Equal(0, listing.DuplicateCount);
    }

    [Fact]
    public void MinimumYear_CutsOffOlderNotes_WithoutSkipping()
    {
        var listing = Parse(LoadFixture("nfse-rtc-summary.html"), minimumYear: 2026);

        // 2026: NT 009 v1.01, 008 v1.02, 008, 007, 006
        Assert.Equal(5, listing.Publications.Count);
        Assert.All(listing.Publications, p => Assert.True(p.PublishedOn.Year >= 2026));
        Assert.Equal(0, listing.SkippedCount);
        Assert.Equal(20, listing.EntryCount);
    }

    [Fact]
    public void MinimumYear_AboveEverything_ReturnsEmpty()
    {
        var listing = Parse(LoadFixture("nfse-rtc-summary.html"), minimumYear: 2100);

        Assert.True(listing.HasListingContainer);
        Assert.Empty(listing.Publications);
    }

    [Fact]
    public void Interpret_DedupesAcrossPages()
    {
        var one = NfsePortalListingParser.ReadPage(Page(Article("NT 017 SE-CGNFSe v1.00", "a.pdf")), PageUri);
        var two = NfsePortalListingParser.ReadPage(Page(Article("NT 017 SE-CGNFSe v1.00", "b.pdf")), PageUri);

        var listing = NfsePortalListingParser.Interpret([.. one.Items, .. two.Items], 2024);

        Assert.Single(listing.Publications);
        Assert.Equal((2, 1), (listing.EntryCount, listing.DuplicateCount));
    }

    [Fact]
    public void AllFixtures_Together_DedupeAndCount()
    {
        string[] names = ["nfse-rtc-summary.html", "nfse-rtc-summary-p2.html", "nfse-producao-restrita-summary.html", "nfse-via-summary.html"];
        var items = names.SelectMany(name => NfsePortalListingParser.ReadPage(LoadFixture(name), PageUri).Items).ToList();

        var listing = NfsePortalListingParser.Interpret(items, 2024);

        Assert.Equal(39, listing.EntryCount);
        Assert.Equal(14, listing.Publications.Count);
        Assert.Equal(0, listing.SkippedCount);
        Assert.Equal(25, listing.ExcludedByTypeCount);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("<html><body><p>nada</p></body></html>")]
    [InlineData("not html at all <<< \u0001")]
    public void Garbage_ReturnsEmptyWithoutContainer(string? html)
    {
        var listing = Parse(html);

        Assert.False(listing.HasListingContainer);
        Assert.Empty(listing.Publications);
        Assert.Equal(0, listing.EntryCount);
    }

    [Fact]
    public void EmptyContainer_IsAValidEmptyListing()
    {
        var listing = Parse(Page());

        Assert.True(listing.HasListingContainer);
        Assert.Empty(listing.Publications);
    }

    [Fact]
    public void ArticleWithoutLink_IsCountedAndExcluded()
    {
        var listing = Parse(Page("<article class=\"tileItem\"><h2 class=\"tileHeadline\">sem link</h2></article>"));

        Assert.Equal((1, 1), (listing.EntryCount, listing.ExcludedByTypeCount));
    }
}
