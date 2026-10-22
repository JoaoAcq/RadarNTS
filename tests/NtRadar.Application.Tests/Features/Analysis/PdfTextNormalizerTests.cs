using NtRadar.Application.Features.Analysis;

namespace NtRadar.Application.Tests.Features.Analysis;

// Normalização do texto extraído: espaços colapsados dentro da linha, quebras de linha preservadas
public class PdfTextNormalizerTests
{
    [Fact]
    public void Normalize_CollapsesSpacesAndTabsWithinLine()
    {
        var text = PdfTextNormalizer.Normalize("Produção   em\t\t01/10/2026");

        Assert.Equal("Produção em 01/10/2026", text);
    }

    [Fact]
    public void Normalize_KeepsLineBreaksBetweenLines()
    {
        var text = PdfTextNormalizer.Normalize("Linha 1\nLinha 2");

        Assert.Equal("Linha 1\nLinha 2", text);
    }

    [Fact]
    public void Normalize_ConvertsCrLfAndCrToLf()
    {
        var text = PdfTextNormalizer.Normalize("A\r\nB\rC");

        Assert.Equal("A\nB\nC", text);
    }

    [Fact]
    public void Normalize_TrimsEachLine()
    {
        var text = PdfTextNormalizer.Normalize("   A  \n\t B \t");

        Assert.Equal("A\nB", text);
    }

    [Fact]
    public void Normalize_CollapsesConsecutiveBlankLinesIntoOne()
    {
        var text = PdfTextNormalizer.Normalize("Parágrafo 1\n\n\n  \n\nParágrafo 2");

        Assert.Equal("Parágrafo 1\n\nParágrafo 2", text);
    }

    [Fact]
    public void Normalize_RemovesLeadingAndTrailingBlankLines()
    {
        var text = PdfTextNormalizer.Normalize("\n\n  \nTexto\n\n \n");

        Assert.Equal("Texto", text);
    }

    [Fact]
    public void Normalize_TreatsNonBreakingSpaceAsSpace()
    {
        var text = PdfTextNormalizer.Normalize("NT\u00A02025.002\u2009v.1.10");

        Assert.Equal("NT 2025.002 v.1.10", text);
    }

    [Fact]
    public void Normalize_RemovesControlAndZeroWidthCharacters()
    {
        var text = PdfTextNormalizer.Normalize("Ho\u0000mo\u200Blogação\u00AD");

        Assert.Equal("Homologação", text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\n \r\n\t")]
    public void Normalize_BlankText_ReturnsEmpty(string raw)
    {
        Assert.Equal(string.Empty, PdfTextNormalizer.Normalize(raw));
    }

    [Fact]
    public void Normalize_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => PdfTextNormalizer.Normalize(null!));
    }

    [Fact]
    public void Compact_JoinsAllWhitespaceIncludingLineBreaksIntoSingleSpace()
    {
        var text = PdfTextNormalizer.Compact("  a partir de\n01/10/2026\t\tem  produção ");

        Assert.Equal("a partir de 01/10/2026 em produção", text);
    }
}
