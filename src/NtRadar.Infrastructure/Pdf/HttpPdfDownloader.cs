using System.Net;
using NtRadar.Application.Features.Collection;

namespace NtRadar.Infrastructure.Pdf;

// Baixa o PDF via HTTP, limita o tamanho e só aceita corpos com a assinatura "%PDF-",
// para que uma página HTML de erro/anti-bot nunca seja tratada (e hasheada) como PDF
public sealed class HttpPdfDownloader(HttpClient httpClient) : IPdfDownloader
{
    public const long DefaultMaxContentBytes = 50L * 1024 * 1024;

    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(120);

    private static ReadOnlySpan<byte> PdfSignature => "%PDF-"u8;

    // Tamanho máximo aceito do corpo, em bytes
    public long MaxContentBytes { get; init; } = DefaultMaxContentBytes;

    public TimeSpan Timeout => httpClient.Timeout;

    // Handler primário com cookies: os links exibirArquivo.aspx ficam em portal ASP.NET que
    // redireciona com AspxAutoDetectCookieSupport=1 e entra em laço sem cookies
    public static HttpClientHandler CreatePrimaryHandler()
    {
        return new HttpClientHandler
        {
            UseCookies = true,
            CookieContainer = new CookieContainer(),
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 10,
            AutomaticDecompression = DecompressionMethods.All,
        };
    }

    // O Timeout do HttpClient só cobre até os cabeçalhos (ResponseHeadersRead); o mesmo limite é aplicado à operação
    // inteira, incluindo a leitura do corpo, por um token ligado ao do chamador. O estouro vira TimeoutException;
    // o cancelamento do chamador segue como OperationCanceledException
    public async Task<DownloadedPdf> DownloadAsync(Uri pdfUrl, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pdfUrl);

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(httpClient.Timeout);

        try
        {
            return await DownloadCoreAsync(pdfUrl, timeoutSource.Token);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested && timeoutSource.IsCancellationRequested)
        {
            throw new TimeoutException($"O download de {pdfUrl} excedeu o limite de {httpClient.Timeout}.", exception);
        }
    }

    private async Task<DownloadedPdf> DownloadCoreAsync(Uri pdfUrl, CancellationToken cancellationToken)
    {
        using var response = await httpClient.GetAsync(pdfUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        var declaredLength = response.Content.Headers.ContentLength;
        if (declaredLength > MaxContentBytes)
        {
            throw new InvalidDataException($"O PDF de {pdfUrl} tem {declaredLength} bytes, acima do limite de {MaxContentBytes} bytes.");
        }

        var content = await ReadLimitedAsync(response.Content, pdfUrl, cancellationToken);
        if (!content.AsSpan().StartsWith(PdfSignature))
        {
            throw new InvalidDataException($"O conteúdo de {pdfUrl} não é um PDF (assinatura %PDF- ausente).");
        }

        return DownloadedPdf.FromContent(pdfUrl, content, response.Content.Headers.ContentType?.MediaType);
    }

    // Lê o corpo aplicando o limite mesmo quando o servidor não informa (ou informa errado) o Content-Length
    private async Task<byte[]> ReadLimitedAsync(HttpContent httpContent, Uri pdfUrl, CancellationToken cancellationToken)
    {
        await using var stream = await httpContent.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];

        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaxContentBytes)
            {
                throw new InvalidDataException($"O PDF de {pdfUrl} excede o limite de {MaxContentBytes} bytes.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
