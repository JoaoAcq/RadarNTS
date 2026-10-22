using System.Text;
using NtRadar.Application.Features.Collection;

namespace NtRadar.Application.Tests.Features.Collection;

// Testes do cálculo do hash SHA-256 usado para identificar o conteúdo do PDF
public class PdfHashTests
{
    [Fact]
    public void Compute_Abc_ReturnsKnownSha256Vector()
    {
        // Vetor de teste padrão do SHA-256 (FIPS 180-2)
        var hash = PdfHash.Compute(Encoding.ASCII.GetBytes("abc"));

        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", hash);
    }

    [Fact]
    public void Compute_Empty_ReturnsKnownSha256Vector()
    {
        var hash = PdfHash.Compute(ReadOnlySpan<byte>.Empty);

        Assert.Equal("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", hash);
    }

    [Fact]
    public void Compute_ReturnsLowercaseHexWith64Chars()
    {
        var hash = PdfHash.Compute(new byte[] { 0x25, 0x50, 0x44, 0x46 });

        Assert.Equal(64, hash.Length);
        Assert.Matches("^[0-9a-f]{64}$", hash);
    }

    [Fact]
    public void DownloadedPdf_FromContent_ComputesHash()
    {
        var content = Encoding.ASCII.GetBytes("abc");
        var uri = new Uri("https://example.com/nt.pdf");

        var pdf = DownloadedPdf.FromContent(uri, content, "application/pdf");

        Assert.Equal(uri, pdf.Uri);
        Assert.Equal(content, pdf.Content);
        Assert.Equal("application/pdf", pdf.ContentType);
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", pdf.Sha256);
    }
}
