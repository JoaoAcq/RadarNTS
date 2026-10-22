using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.Collection;
using NtRadar.Infrastructure.Pdf;

namespace NtRadar.Infrastructure.Tests.Pdf;

public sealed class HttpPdfDownloaderTests
{
    private static readonly Uri PdfUrl = new("https://www.nfe.fazenda.gov.br/portal/exibirArquivo.aspx?conteudo=fpJlwzhffcQ=");

    private static readonly byte[] PdfBytes = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj\n<<>>\nendobj\n%%EOF\n");

    // Handler falso: nenhum teste acessa a rede
    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(respond(request));
        }
    }

    // Conteúdo sem Content-Length, para forçar a verificação de tamanho durante a leitura
    private sealed class UnknownLengthContent(byte[] body) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            return stream.WriteAsync(body).AsTask();
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    // Corpo que nunca termina: a leitura só sai pelo cancelamento do token
    private sealed class HangingStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static HttpResponseMessage Response(byte[] body, string mediaType, HttpStatusCode status = HttpStatusCode.OK)
    {
        var content = new ByteArrayContent(body);
        content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        return new HttpResponseMessage(status) { Content = content };
    }

    [Fact]
    public async Task DownloadAsync_Success_ReturnsContentAndHash()
    {
        var handler = new FakeHandler(_ => Response(PdfBytes, "application/pdf"));
        var downloader = new HttpPdfDownloader(new HttpClient(handler));

        var result = await downloader.DownloadAsync(PdfUrl, CancellationToken.None);

        Assert.Equal(PdfBytes, result.Content);
        Assert.Equal(PdfHash.Compute(PdfBytes), result.Sha256);
        Assert.Equal(PdfUrl, result.Uri);
        Assert.Equal("application/pdf", result.ContentType);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(PdfUrl, request.RequestUri);
    }

    [Fact]
    public async Task DownloadAsync_PdfServedAsOctetStream_IsAccepted()
    {
        // O portal pode servir o PDF com tipo genérico; o que vale é a assinatura %PDF-
        var handler = new FakeHandler(_ => Response(PdfBytes, "application/octet-stream"));
        var downloader = new HttpPdfDownloader(new HttpClient(handler));

        var result = await downloader.DownloadAsync(PdfUrl, CancellationToken.None);

        Assert.Equal(PdfHash.Compute(PdfBytes), result.Sha256);
    }

    [Fact]
    public async Task DownloadAsync_NotFound_ThrowsHttpRequestException()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var downloader = new HttpPdfDownloader(new HttpClient(handler));

        await Assert.ThrowsAsync<HttpRequestException>(() => downloader.DownloadAsync(PdfUrl, CancellationToken.None));
    }

    [Fact]
    public async Task DownloadAsync_HtmlBody_ThrowsInvalidDataException()
    {
        // Página de erro/anti-bot com status 200 nunca pode ser tratada como PDF
        var html = Encoding.UTF8.GetBytes("<html><body>Acesso negado</body></html>");
        var handler = new FakeHandler(_ => Response(html, "text/html"));
        var downloader = new HttpPdfDownloader(new HttpClient(handler));

        await Assert.ThrowsAsync<InvalidDataException>(() => downloader.DownloadAsync(PdfUrl, CancellationToken.None));
    }

    [Fact]
    public async Task DownloadAsync_EmptyBody_ThrowsInvalidDataException()
    {
        var handler = new FakeHandler(_ => Response([], "application/pdf"));
        var downloader = new HttpPdfDownloader(new HttpClient(handler));

        await Assert.ThrowsAsync<InvalidDataException>(() => downloader.DownloadAsync(PdfUrl, CancellationToken.None));
    }

    [Fact]
    public async Task DownloadAsync_ContentLengthAboveLimit_ThrowsInvalidDataException()
    {
        var body = new byte[PdfBytes.Length + 100];
        PdfBytes.CopyTo(body, 0);
        var handler = new FakeHandler(_ => Response(body, "application/pdf"));
        var downloader = new HttpPdfDownloader(new HttpClient(handler)) { MaxContentBytes = PdfBytes.Length };

        await Assert.ThrowsAsync<InvalidDataException>(() => downloader.DownloadAsync(PdfUrl, CancellationToken.None));
    }

    [Fact]
    public async Task DownloadAsync_UnknownLengthAboveLimit_ThrowsInvalidDataException()
    {
        // Sem Content-Length o limite é aplicado durante a leitura do corpo
        var body = new byte[PdfBytes.Length + 100];
        PdfBytes.CopyTo(body, 0);
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new UnknownLengthContent(body) });
        var downloader = new HttpPdfDownloader(new HttpClient(handler)) { MaxContentBytes = PdfBytes.Length };

        await Assert.ThrowsAsync<InvalidDataException>(() => downloader.DownloadAsync(PdfUrl, CancellationToken.None));
    }

    [Fact]
    public async Task DownloadAsync_ExactlyAtLimit_Succeeds()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new UnknownLengthContent(PdfBytes) });
        var downloader = new HttpPdfDownloader(new HttpClient(handler)) { MaxContentBytes = PdfBytes.Length };

        var result = await downloader.DownloadAsync(PdfUrl, CancellationToken.None);

        Assert.Equal(PdfBytes, result.Content);
        Assert.Null(result.ContentType);
    }

    [Fact]
    public async Task DownloadAsync_BodyNeverFinishes_TimesOut()
    {
        // Pendência da T-203: com ResponseHeadersRead o Timeout do HttpClient para nos cabeçalhos;
        // o downloader aplica o mesmo limite à leitura do corpo
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new HangingStream()) });
        var downloader = new HttpPdfDownloader(new HttpClient(handler) { Timeout = TimeSpan.FromMilliseconds(200) });

        var download = downloader.DownloadAsync(PdfUrl, CancellationToken.None);
        var finished = await Task.WhenAny(download, Task.Delay(TimeSpan.FromSeconds(10)));

        Assert.Same(download, finished);
        await Assert.ThrowsAsync<TimeoutException>(() => download);
    }

    [Fact]
    public async Task DownloadAsync_CallerCancellation_IsNotReportedAsTimeout()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new HangingStream()) });
        var downloader = new HttpPdfDownloader(new HttpClient(handler));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        // Cancelamento do chamador segue como cancelamento (não vira TimeoutException)
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => downloader.DownloadAsync(PdfUrl, cancellation.Token));
    }

    [Fact]
    public void DefaultMaxContentBytes_Is50Megabytes()
    {
        Assert.Equal(50L * 1024 * 1024, HttpPdfDownloader.DefaultMaxContentBytes);
    }

    [Fact]
    public void CreatePrimaryHandler_EnablesCookiesAndRedirects()
    {
        // Os links exibirArquivo.aspx ficam no mesmo portal ASP.NET, que exige cookies
        using var handler = HttpPdfDownloader.CreatePrimaryHandler();

        Assert.True(handler.UseCookies);
        Assert.NotNull(handler.CookieContainer);
        Assert.True(handler.AllowAutoRedirect);
    }

    [Fact]
    public void AddInfrastructure_RegistersPdfDownloaderWithTimeout()
    {
        var services = new ServiceCollection();
        services.AddInfrastructure(new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();

        var downloader = provider.GetRequiredService<IPdfDownloader>();

        var concrete = Assert.IsType<HttpPdfDownloader>(downloader);
        Assert.Equal(HttpPdfDownloader.DefaultTimeout, concrete.Timeout);
    }
}
