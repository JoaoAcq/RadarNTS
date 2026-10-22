using System.Text;
using NtRadar.Application.Features.Collection;

namespace NtRadar.Application.Tests.Fakes;

// Downloader falso: o conteúdo de cada URL é configurável (padrão: texto derivado da URL); registra os downloads
internal sealed class FakePdfDownloader : IPdfDownloader
{
    private readonly Dictionary<Uri, byte[]> _contents = [];
    private readonly Dictionary<Uri, Exception> _failures = [];
    private readonly HashSet<Uri> _hanging = [];

    public List<Uri> Downloads { get; } = [];

    // Conteúdo padrão de uma URL: o hash dele é o que a coleta grava quando nada foi configurado
    public static byte[] DefaultContent(Uri uri) => Encoding.ASCII.GetBytes("%PDF-1.4 " + uri);

    public static string DefaultHash(Uri uri) => PdfHash.Compute(DefaultContent(uri));

    public void Serve(Uri uri, string content) => _contents[uri] = Encoding.ASCII.GetBytes(content);

    public void Fail(Uri uri, Exception exception) => _failures[uri] = exception;

    public void Hang(Uri uri) => _hanging.Add(uri);

    public async Task<DownloadedPdf> DownloadAsync(Uri pdfUrl, CancellationToken cancellationToken)
    {
        Downloads.Add(pdfUrl);

        if (_hanging.Contains(pdfUrl))
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        if (_failures.TryGetValue(pdfUrl, out Exception? failure))
        {
            throw failure;
        }

        byte[] content = _contents.TryGetValue(pdfUrl, out byte[]? configured) ? configured : DefaultContent(pdfUrl);
        return DownloadedPdf.FromContent(pdfUrl, content, "application/pdf");
    }
}
