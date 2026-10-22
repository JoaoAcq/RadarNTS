using NtRadar.Application.Features.Analysis;

namespace NtRadar.Application.Tests.Features.Analysis;

// Texto do PDF por página: ordem, texto completo e localização do trecho de origem (T-303)
public class PdfTextTests
{
    private static PdfText TwoPages()
    {
        return new PdfText(
        [
            new PdfPage(1, "Nota Técnica 2025.002\nAmbiente de homologação: 01/09/2026"),
            new PdfPage(2, "Produção a partir de\n01/10/2026"),
        ]);
    }

    [Fact]
    public void Constructor_KeepsPagesInOrder()
    {
        var text = TwoPages();

        Assert.Equal(2, text.PageCount);
        Assert.Equal([1, 2], text.Pages.Select(page => page.Number));
    }

    [Fact]
    public void Constructor_PagesOutOfSequence_Throws()
    {
        Assert.Throws<ArgumentException>(() => new PdfText([new PdfPage(2, "a"), new PdfPage(1, "b")]));
        Assert.Throws<ArgumentException>(() => new PdfText([new PdfPage(1, "a"), new PdfPage(3, "b")]));
    }

    [Fact]
    public void Constructor_NullPageText_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new PdfText([new PdfPage(1, null!)]));
    }

    [Fact]
    public void FullText_JoinsPagesWithBlankLine()
    {
        var text = TwoPages();

        Assert.Equal(
            "Nota Técnica 2025.002\nAmbiente de homologação: 01/09/2026\n\nProdução a partir de\n01/10/2026",
            text.FullText);
    }

    [Fact]
    public void FullText_EmptyPageKeepsItsSeparator()
    {
        var text = new PdfText([new PdfPage(1, "A"), new PdfPage(2, string.Empty), new PdfPage(3, "B")]);

        Assert.Equal("A\n\n\n\nB", text.FullText);
    }

    [Fact]
    public void HasText_FalseWhenAllPagesAreEmpty()
    {
        Assert.False(new PdfText([new PdfPage(1, string.Empty), new PdfPage(2, string.Empty)]).HasText);
        Assert.False(new PdfText([]).HasText);
        Assert.True(TwoPages().HasText);
    }

    [Fact]
    public void FindPageNumber_ExactExcerpt_ReturnsPage()
    {
        Assert.Equal(1, TwoPages().FindPageNumber("Ambiente de homologação: 01/09/2026"));
    }

    [Fact]
    public void FindPageNumber_IgnoresWhitespaceDifferencesAndLineBreaks()
    {
        // A IA costuma devolver o trecho numa linha só, sem a quebra do PDF
        Assert.Equal(2, TwoPages().FindPageNumber("Produção   a partir de 01/10/2026"));
    }

    [Fact]
    public void FindPageNumber_IgnoresCase()
    {
        Assert.Equal(2, TwoPages().FindPageNumber("PRODUÇÃO A PARTIR DE"));
    }

    [Fact]
    public void FindPageNumber_ExcerptAcrossPages_ReturnsPageWhereItStarts()
    {
        Assert.Equal(1, TwoPages().FindPageNumber("homologação: 01/09/2026 Produção a partir"));
    }

    [Fact]
    public void FindPageNumber_NotFound_ReturnsNull()
    {
        Assert.Null(TwoPages().FindPageNumber("31/12/2030"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n ")]
    public void FindPageNumber_BlankExcerpt_ReturnsNull(string excerpt)
    {
        Assert.Null(TwoPages().FindPageNumber(excerpt));
    }

    [Fact]
    public void FindPageNumber_SkipsEmptyPages()
    {
        var text = new PdfText([new PdfPage(1, "A"), new PdfPage(2, string.Empty), new PdfPage(3, "Data 01/10/2026")]);

        Assert.Equal(3, text.FindPageNumber("01/10/2026"));
    }

    [Fact]
    public void FindPageNumber_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => TwoPages().FindPageNumber(null!));
    }

    [Fact]
    public void FindPageNumber_SeveralSearchesOnSameText_ReturnConsistentResults()
    {
        // O índice compacto é montado na primeira busca e reaproveitado (um trecho por marco na T-303)
        var text = TwoPages();

        Assert.Equal(2, text.FindPageNumber("01/10/2026"));
        Assert.Equal(1, text.FindPageNumber("01/09/2026"));
        Assert.Null(text.FindPageNumber("31/12/2030"));
        Assert.Equal(2, text.FindPageNumber("01/10/2026"));
    }

    // Revisão da T-301: a IA devolve a palavra inteira, o PDF a quebrou com hífen no fim da linha
    [Fact]
    public void FindPageNumber_ToleratesLineBreakHyphenation()
    {
        var text = new PdfText(
        [
            new PdfPage(1, "Introdução"),
            new PdfPage(2, "O ambiente de homolo-\ngação estará disponível em 01/09/2026."),
        ]);

        Assert.Equal(2, text.FindPageNumber("ambiente de homologação estará disponível em 01/09/2026"));
        Assert.Equal(2, text.FindPageNumber("ambiente de homolo- gação estará disponível"));
    }

    [Fact]
    public void FindPageNumber_KeepsMatchingRealHyphensBrokenAtTheLineEnd()
    {
        var text = new PdfText([new PdfPage(1, "Leiaute da NF-\ne versão 4.00 a partir de 01/09/2026.")]);

        Assert.Equal(1, text.FindPageNumber("Leiaute da NF-e versão 4.00"));
    }

    [Fact]
    public void FindPageNumber_IgnoresAccentDifferences()
    {
        var text = TwoPages();

        Assert.Equal(1, text.FindPageNumber("Ambiente de homologacao: 01/09/2026"));
        Assert.Equal(2, text.FindPageNumber("PRODUCAO a partir de 01/10/2026"));
    }

    [Fact]
    public void FindPageNumber_ToleratesCompatibilityForms()
    {
        // Ligadura "ﬁ" do PDF e o mesmo texto já normalizado (NFKC) pelo prompt
        var text = new PdfText([new PdfPage(1, "Data ﬁnal de produção: 01/10/2026")]);

        Assert.Equal(1, text.FindPageNumber("Data final de produção: 01/10/2026"));
    }

    [Fact]
    public void FindPageNumber_DifferentWords_StillNotFound()
    {
        Assert.Null(TwoPages().FindPageNumber("Ambiente de produção: 01/09/2026"));
    }

    [Fact]
    public void GetPage_ReturnsPageByOneBasedNumber()
    {
        var text = TwoPages();

        Assert.Equal("Produção a partir de\n01/10/2026", text.GetPage(2).Text);
        Assert.Throws<ArgumentOutOfRangeException>(() => text.GetPage(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => text.GetPage(3));
    }
}
