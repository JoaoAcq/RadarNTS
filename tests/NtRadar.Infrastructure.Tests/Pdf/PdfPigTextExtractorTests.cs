using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.Analysis;
using NtRadar.Infrastructure.Pdf;

namespace NtRadar.Infrastructure.Tests.Pdf;

// T-301: extração do texto do PDF por página com PdfPig (PDFs gerados em memória)
public sealed class PdfPigTextExtractorTests
{
    private static readonly string[] FirstPage =
    [
        "Nota Técnica 2025.002 - Versão 1.10",
        "Homologação a partir de 01/09/2026",
    ];

    private static readonly string[] SecondPage =
    [
        "Produção a partir de 01/10/2026",
        "Obrigatoriedade: emissão de NF-e com informações adicionais",
    ];

    private readonly PdfPigTextExtractor _extractor = new();

    [Fact]
    public async Task ExtractAsync_TwoPages_ReturnsPagesInOrderWithText()
    {
        var pdf = TestPdfFactory.Build(FirstPage, SecondPage);

        var text = await _extractor.ExtractAsync(pdf, CancellationToken.None);

        Assert.Equal(2, text.PageCount);
        Assert.Equal([1, 2], text.Pages.Select(page => page.Number));
        Assert.Equal(string.Join('\n', FirstPage), text.Pages[0].Text);
        Assert.Equal(string.Join('\n', SecondPage), text.Pages[1].Text);
    }

    [Fact]
    public async Task ExtractAsync_PdfFromPdfDocumentBuilder_ReturnsPagesInOrderWithText()
    {
        var pdf = TestPdfFactory.BuildWithPdfPig(
            ["Nota Tecnica 2025.002", "Homologacao a partir de 01/09/2026"],
            ["Producao a partir de 01/10/2026"]);

        var text = await _extractor.ExtractAsync(pdf, CancellationToken.None);

        Assert.Equal(2, text.PageCount);
        Assert.Equal("Nota Tecnica 2025.002\nHomologacao a partir de 01/09/2026", text.Pages[0].Text);
        Assert.Equal("Producao a partir de 01/10/2026", text.Pages[1].Text);
    }

    [Fact]
    public async Task ExtractAsync_KeepsPortugueseAccentsAndDates()
    {
        var pdf = TestPdfFactory.Build(["Ação de produção em 01/10/2026: é obrigatório, não opcional"]);

        var text = await _extractor.ExtractAsync(pdf, CancellationToken.None);

        Assert.Equal("Ação de produção em 01/10/2026: é obrigatório, não opcional", text.Pages[0].Text);
    }

    [Fact]
    public async Task ExtractAsync_ExcerptCanBeLocatedBackToItsPage()
    {
        var pdf = TestPdfFactory.Build(FirstPage, SecondPage);

        var text = await _extractor.ExtractAsync(pdf, CancellationToken.None);

        Assert.Equal(2, text.FindPageNumber("Produção a partir de 01/10/2026"));
        Assert.Equal(1, text.FindPageNumber("homologação a partir de 01/09/2026"));
    }

    [Fact]
    public async Task ExtractAsync_EmptyPage_IsKeptWithEmptyText()
    {
        var pdf = TestPdfFactory.Build(FirstPage, [], SecondPage);

        var text = await _extractor.ExtractAsync(pdf, CancellationToken.None);

        Assert.Equal(3, text.PageCount);
        Assert.Equal(string.Empty, text.Pages[1].Text);
        Assert.Equal(3, text.FindPageNumber("Produção a partir de 01/10/2026"));
    }

    [Fact]
    public async Task ExtractAsync_OnlyEmptyPages_ReturnsTextWithoutContent()
    {
        var pdf = TestPdfFactory.Build([], []);

        var text = await _extractor.ExtractAsync(pdf, CancellationToken.None);

        Assert.Equal(2, text.PageCount);
        Assert.False(text.HasText);
    }

    [Fact]
    public async Task ExtractAsync_GarbageBytes_ThrowsInvalidDataException()
    {
        var garbage = Encoding.UTF8.GetBytes("<html><body>Acesso negado</body></html>");

        await Assert.ThrowsAsync<InvalidDataException>(() => _extractor.ExtractAsync(garbage, CancellationToken.None));
    }

    [Fact]
    public async Task ExtractAsync_EmptyContent_ThrowsInvalidDataException()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => _extractor.ExtractAsync([], CancellationToken.None));
    }

    [Fact]
    public async Task ExtractAsync_PdfSignatureWithCorruptedBody_ThrowsInvalidDataException()
    {
        var corrupted = Encoding.ASCII.GetBytes("%PDF-1.7\nisto não é um PDF de verdade\n%%EOF\n");

        await Assert.ThrowsAsync<InvalidDataException>(() => _extractor.ExtractAsync(corrupted, CancellationToken.None));
    }

    [Fact]
    public async Task ExtractAsync_TruncatedPdf_ThrowsInvalidDataException()
    {
        var pdf = TestPdfFactory.Build(FirstPage, SecondPage);
        var truncated = pdf.AsSpan(0, pdf.Length / 3).ToArray();

        await Assert.ThrowsAsync<InvalidDataException>(() => _extractor.ExtractAsync(truncated, CancellationToken.None));
    }

    [Fact]
    public async Task ExtractAsync_EncryptedPdfRequiringPassword_ThrowsEncryptedPdfException()
    {
        var pdf = TestPdfFactory.BuildEncryptedRequiringPassword();

        var exception = await Assert.ThrowsAsync<EncryptedPdfException>(() => _extractor.ExtractAsync(pdf, CancellationToken.None));
        Assert.Contains("senha", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ExtractAsync_MorePagesThanLimit_ThrowsInvalidDataException()
    {
        var extractor = new PdfPigTextExtractor { MaxPages = 2 };
        var pdf = TestPdfFactory.Build(FirstPage, SecondPage, ["Página 3"]);

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() => extractor.ExtractAsync(pdf, CancellationToken.None));
        Assert.Contains("3", exception.Message, StringComparison.Ordinal);
        Assert.Contains("2", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExtractAsync_PagesWithinLimit_Succeeds()
    {
        var extractor = new PdfPigTextExtractor { MaxPages = 2 };
        var pdf = TestPdfFactory.Build(FirstPage, SecondPage);

        var text = await extractor.ExtractAsync(pdf, CancellationToken.None);

        Assert.Equal(2, text.PageCount);
    }

    [Fact]
    public void MaxPages_DefaultIs300()
    {
        Assert.Equal(300, PdfPigTextExtractor.DefaultMaxPages);
        Assert.Equal(300, new PdfPigTextExtractor().MaxPages);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void MaxPages_NotPositive_Throws(int maxPages)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PdfPigTextExtractor { MaxPages = maxPages });
    }

    [Fact]
    public async Task ExtractAsync_CanceledToken_ThrowsOperationCanceledException()
    {
        var pdf = TestPdfFactory.Build(FirstPage);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _extractor.ExtractAsync(pdf, source.Token));
    }

    [Fact]
    public async Task ExtractAsync_Null_ThrowsArgumentNullException()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => _extractor.ExtractAsync(null!, CancellationToken.None));
    }

    [Fact]
    public void AddInfrastructure_RegistersPdfTextExtractor()
    {
        IConfiguration configuration = new ConfigurationBuilder().Build();

        using var provider = new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();

        Assert.IsType<PdfPigTextExtractor>(provider.GetRequiredService<IPdfTextExtractor>());
    }
    // Revisão da T-301: só as chamadas ao PdfPig passam pela conversão de exceções, sempre com a exceção interna
    [Fact]
    public void ReadPdf_PdfPigEncryptedException_BecomesEncryptedPdfExceptionWithInner()
    {
        var original = new UglyToad.PdfPig.Exceptions.PdfDocumentEncryptedException("cifrado");

        var exception = Assert.Throws<EncryptedPdfException>(() => PdfPigTextExtractor.ReadPdf<int>(() => throw original));

        Assert.Same(original, exception.InnerException);
    }

    [Fact]
    public void ReadPdf_ParsingFailure_BecomesInvalidDataExceptionWithInner()
    {
        var original = new UglyToad.PdfPig.Core.PdfDocumentFormatException("xref quebrada");

        var exception = Assert.Throws<InvalidDataException>(() => PdfPigTextExtractor.ReadPdf<int>(() => throw original));

        Assert.Same(original, exception.InnerException);
    }

    [Fact]
    public void ReadPdf_Cancellation_IsNotConverted()
    {
        Assert.Throws<OperationCanceledException>(() => PdfPigTextExtractor.ReadPdf<int>(() => throw new OperationCanceledException()));
    }

    [Fact]
    public void ReadPdf_Success_ReturnsValue()
    {
        Assert.Equal(42, PdfPigTextExtractor.ReadPdf(() => 42));
    }
}
