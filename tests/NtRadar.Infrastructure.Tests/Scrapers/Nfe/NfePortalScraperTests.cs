using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NtRadar.Application.Features.Collection;
using NtRadar.Infrastructure.Scrapers.Nfe;

namespace NtRadar.Infrastructure.Tests.Scrapers.Nfe;

public sealed class NfePortalScraperTests
{
    private const string ValidListing =
        "<html><body><div class=\"indentacaoConteudo\"><p class=\"tituloSessao\">Documentos vigentes</p><div class=\"indentacaoNormal\">"
        + "<p><a target=\"_blank\" href=\"exibirArquivo.aspx?conteudo=fpJlwzhffcQ=\"><span class=\"tituloConteudo\">Nota Técnica 2026.007 v.1.10 - Publicada em 01/10/2026 </span></a><br />Regras de validação<br /></p>"
        + "</div></div></body></html>";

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

    // Logger falso que guarda as mensagens registradas
    private sealed class FakeLogger : ILogger<NfePortalScraper>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception)));
        }
    }

    private static string Entry(string title)
    {
        return $"<p><a href=\"x.pdf\"><span class=\"tituloConteudo\">{title}</span></a><br />Descrição<br /></p>";
    }

    private static string Listing(params string[] entries)
    {
        return "<html><body><div class=\"indentacaoConteudo\"><p class=\"tituloSessao\">Documentos vigentes</p>" + string.Concat(entries) + "</div></body></html>";
    }

    private static HttpResponseMessage Html(byte[] body, string? charset)
    {
        var content = new ByteArrayContent(body);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/html") { CharSet = charset };
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    // Sem corte por padrão (MinimumYear = 0): os testes de leitura usam datas de qualquer ano
    private static NfePortalScraper CreateScraper(FakeHandler handler, FakeLogger? logger = null, int minimumYear = 0)
    {
        return new NfePortalScraper(
            new HttpClient(handler),
            Options.Create(new NfePortalOptions { MinimumYear = minimumYear }),
            logger ?? new FakeLogger());
    }

    [Fact]
    public async Task CollectAsync_WithMinimumYear_KeepsOnlyPublicationsFromThatYearOn()
    {
        var html = Listing(
            Entry("Nota Técnica 2019.001 v.1.60 - Publicada em 10/03/2025"),
            Entry("Nota Técnica 2023.002 v.1.00 - Publicada em 05/12/2023"),
            Entry("Nota Técnica 2026.001 v.1.00 - Publicada em 02/01/2026"));
        var handler = new FakeHandler(_ => Html(Encoding.UTF8.GetBytes(html), "utf-8"));

        var publications = await CreateScraper(handler, minimumYear: 2024).CollectAsync(CancellationToken.None);

        Assert.Equal(["2019.001", "2026.001"], publications.Select(publication => publication.Number).Order().ToArray());
    }

    [Fact]
    public async Task CollectForMaintenanceAsync_OlderPublicationsAreNotCountedAsSkipped()
    {
        var html = Listing(
            Entry("Nota Técnica 2023.002 v.1.00 - Publicada em 05/12/2023"),
            Entry("Nota Técnica 2026.001 v.1.00 - Publicada em 02/01/2026"));
        var handler = new FakeHandler(_ => Html(Encoding.UTF8.GetBytes(html), "utf-8"));

        var listing = await CreateScraper(handler, minimumYear: 2024).CollectForMaintenanceAsync(CancellationToken.None);

        Assert.Single(listing.Publications);
        Assert.Equal(0, listing.SkippedCount);
    }

    [Fact]
    public void Options_DefaultMinimumYear_Is2024()
    {
        Assert.Equal(2024, new NfePortalOptions().MinimumYear);
    }

    [Fact]
    public async Task CollectAsync_AllEntriesSkipped_Throws()
    {
        // Itens encontrados mas nenhum interpretado: o formato do título mudou
        var html = Listing(Entry("Documento 1"), Entry("Documento 2"));
        var handler = new FakeHandler(_ => Html(Encoding.UTF8.GetBytes(html), "utf-8"));
        var scraper = CreateScraper(handler);

        await Assert.ThrowsAsync<InvalidDataException>(() => scraper.CollectAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CollectAsync_PartialSkip_LogsWarningWithSkippedCount()
    {
        var html = Listing(
            Entry("Nota Técnica 2026.007 v.1.10 - Publicada em 01/10/2026"),
            Entry("Documento 1"),
            Entry("Documento 2"));
        var handler = new FakeHandler(_ => Html(Encoding.UTF8.GetBytes(html), "utf-8"));
        var logger = new FakeLogger();
        var scraper = CreateScraper(handler, logger);

        var result = await scraper.CollectAsync(CancellationToken.None);

        Assert.Single(result);
        var warning = Assert.Single(logger.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains("2", warning.Message);
    }

    [Fact]
    public async Task CollectAsync_NoSkips_LogsNoWarning()
    {
        var handler = new FakeHandler(_ => Html(Encoding.UTF8.GetBytes(ValidListing), "utf-8"));
        var logger = new FakeLogger();
        var scraper = CreateScraper(handler, logger);

        await scraper.CollectAsync(CancellationToken.None);

        Assert.DoesNotContain(logger.Entries, e => e.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task CollectForMaintenanceAsync_PartialSkip_ReportsSkippedCount()
    {
        var html = Listing(
            Entry("Nota Técnica 2026.007 v.1.10 - Publicada em 01/10/2026"),
            Entry("Documento 1"),
            Entry("Documento 2"));
        var scraper = CreateScraper(new FakeHandler(_ => Html(Encoding.UTF8.GetBytes(html), "utf-8")));

        var result = await scraper.CollectForMaintenanceAsync(CancellationToken.None);

        Assert.Single(result.Publications);
        Assert.Equal(3, result.EntryCount);
        Assert.Equal(2, result.SkippedCount);
    }

    [Fact]
    public async Task CollectForMaintenanceAsync_NoSkips_ReportsZeroSkipped()
    {
        var scraper = CreateScraper(new FakeHandler(_ => Html(Encoding.UTF8.GetBytes(ValidListing), "utf-8")));

        var result = await scraper.CollectForMaintenanceAsync(CancellationToken.None);

        Assert.Equal((1, 1, 0), (result.Publications.Count, result.EntryCount, result.SkippedCount));
    }

    [Fact]
    public async Task CollectForMaintenanceAsync_AllEntriesSkipped_Throws()
    {
        var html = Listing(Entry("Documento 1"));
        var scraper = CreateScraper(new FakeHandler(_ => Html(Encoding.UTF8.GetBytes(html), "utf-8")));

        await Assert.ThrowsAsync<InvalidDataException>(() => scraper.CollectForMaintenanceAsync(CancellationToken.None));
    }

    [Fact]
    public void Identity_IsNfePortal()
    {
        var scraper = CreateScraper(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));

        Assert.Equal("nfe-portal", scraper.SourceName);
        Assert.Equal("NFE", scraper.CategoryCode);
    }

    [Fact]
    public async Task CollectAsync_Success_ReturnsParsedPublications()
    {
        var handler = new FakeHandler(_ => Html(Encoding.UTF8.GetBytes(ValidListing), "utf-8"));
        var scraper = CreateScraper(handler);

        var result = await scraper.CollectAsync(CancellationToken.None);

        var item = Assert.Single(result);
        Assert.Equal("2026.007", item.Number);
        Assert.Equal("1.10", item.Version);
        Assert.Equal(new DateOnly(2026, 10, 1), item.PublishedOn);
        Assert.Equal(new Uri("https://www.nfe.fazenda.gov.br/portal/exibirArquivo.aspx?conteudo=fpJlwzhffcQ="), item.PdfUrl);
        Assert.Equal("Regras de validação", item.Title);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(NfePortalScraper.ListingUrl, request.RequestUri);
    }

    [Theory]
    [InlineData("ISO-8859-1")]
    [InlineData(null)]
    public async Task CollectAsync_Latin1Body_IsDecodedCorrectly(string? charset)
    {
        var handler = new FakeHandler(_ => Html(Encoding.Latin1.GetBytes(ValidListing), charset));
        var scraper = CreateScraper(handler);

        var result = await scraper.CollectAsync(CancellationToken.None);

        Assert.Equal("Regras de validação", Assert.Single(result).Title);
    }

    [Fact]
    public async Task CollectAsync_Http500_Throws()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        var scraper = CreateScraper(handler);

        await Assert.ThrowsAsync<HttpRequestException>(() => scraper.CollectAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CollectAsync_PageWithoutListing_Throws()
    {
        // Página de erro/anti-bot ou layout alterado: não é uma listagem vazia, é falha de interpretação
        var handler = new FakeHandler(_ => Html(Encoding.UTF8.GetBytes("<html><body>Serviço indisponível</body></html>"), "utf-8"));
        var scraper = CreateScraper(handler);

        await Assert.ThrowsAsync<InvalidDataException>(() => scraper.CollectAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CollectAsync_EmptyListingContainer_ReturnsEmptyList()
    {
        var html = "<html><body><div class=\"indentacaoConteudo\"><p class=\"tituloSessao\">Documentos vigentes</p></div></body></html>";
        var handler = new FakeHandler(_ => Html(Encoding.UTF8.GetBytes(html), "utf-8"));
        var scraper = CreateScraper(handler);

        var result = await scraper.CollectAsync(CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public void CreatePrimaryHandler_EnablesCookiesAndRedirects()
    {
        // O portal redireciona (302) com AspxAutoDetectCookieSupport=1 e exige cookies para não entrar em laço
        using var handler = NfePortalScraper.CreatePrimaryHandler();

        Assert.True(handler.UseCookies);
        Assert.NotNull(handler.CookieContainer);
        Assert.True(handler.AllowAutoRedirect);
    }

    [Fact]
    public void AddInfrastructure_RegistersNfeScraper()
    {
        var services = new ServiceCollection();
        services.AddInfrastructure(new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();

        var scrapers = provider.GetServices<INoteSourceScraper>().ToList();

        Assert.Contains(scrapers, s => s is NfePortalScraper);
    }
}
