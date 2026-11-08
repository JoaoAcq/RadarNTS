using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NtRadar.Application.Features.Collection;
using NtRadar.Infrastructure.Scrapers.Mdfe;
using NtRadar.Infrastructure.Scrapers.Cte;
using NtRadar.Infrastructure.Scrapers.Nfe;

namespace NtRadar.Infrastructure.Tests.Scrapers.Mdfe;

public sealed class MdfePortalScraperTests
{
    private const string ValidListing =
        "<html><body><div class=\"indentacaoConteudo\"><p class=\"tituloSessao\">2026</p><div class=\"indentacaoNormal\">"
        + "<p><a target=\"_blank\" href=\"exibirArquivo.aspx?conteudo=fpJlwzhffcQ=\"><span class=\"tituloConteudo\">Nota Técnica MDF-e 2026.004 v.1.00 - Publicada em 01/10/2026 </span></a><br />Regras de validação do MDF-e<br /></p>"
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

    private sealed class FakeLogger : ILogger<MdfePortalScraper>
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

    private static string Entry(string title, string description = "Descrição do MDF-e")
    {
        return $"<p><a href=\"x.pdf\"><span class=\"tituloConteudo\">{title}</span></a><br />{description}<br /></p>";
    }

    private static string Listing(params string[] entries)
    {
        return "<html><body><div class=\"indentacaoConteudo\"><p class=\"tituloSessao\">2026</p>" + string.Concat(entries) + "</div></body></html>";
    }

    private static HttpResponseMessage Html(byte[] body, string? charset)
    {
        var content = new ByteArrayContent(body);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/html") { CharSet = charset };
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    private static HttpResponseMessage Utf8(string html)
    {
        return Html(Encoding.UTF8.GetBytes(html), "utf-8");
    }

    private static MdfePortalScraper CreateScraper(FakeHandler handler, FakeLogger? logger = null, int minimumYear = 2024)
    {
        return new MdfePortalScraper(new HttpClient(handler), Options.Create(new MdfePortalOptions { MinimumYear = minimumYear }), logger ?? new FakeLogger());
    }

    [Fact]
    public void Identity_IsMdfePortal()
    {
        var scraper = CreateScraper(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));

        Assert.Equal("mdfe-portal", scraper.SourceName);
        Assert.Equal("MDFE", scraper.CategoryCode);
    }

    [Fact]
    public async Task CollectAsync_Success_ReturnsParsedPublications()
    {
        var handler = new FakeHandler(_ => Utf8(ValidListing));
        var scraper = CreateScraper(handler);

        var result = await scraper.CollectAsync(CancellationToken.None);

        var item = Assert.Single(result);
        Assert.Equal("2026.004", item.Number);
        Assert.Equal("1.00", item.Version);
        Assert.Equal(new Uri("https://www.cte.fazenda.gov.br/portal/exibirArquivo.aspx?conteudo=fpJlwzhffcQ="), item.PdfUrl);
        Assert.Equal("Regras de validação do MDF-e", item.Title);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(MdfePortalScraper.ListingUrl, request.RequestUri);
        Assert.Equal(CtePortalScraper.ListingUrl, MdfePortalScraper.ListingUrl);
    }

    [Fact]
    public async Task CollectAsync_UsesConfiguredMinimumYear()
    {
        var scraper = CreateScraper(new FakeHandler(_ => Utf8(ValidListing)), minimumYear: 2027);

        // Seção 2026 fica abaixo do corte: listagem válida, mas sem itens no escopo
        Assert.Empty(await scraper.CollectAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("ISO-8859-1")]
    [InlineData(null)]
    public async Task CollectAsync_Latin1Body_IsDecodedCorrectly(string? charset)
    {
        var scraper = CreateScraper(new FakeHandler(_ => Html(Encoding.Latin1.GetBytes(ValidListing), charset)));

        Assert.Equal("Regras de validação do MDF-e", Assert.Single(await scraper.CollectAsync(CancellationToken.None)).Title);
    }

    [Fact]
    public async Task CollectAsync_Http500_Throws()
    {
        var scraper = CreateScraper(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)));

        await Assert.ThrowsAsync<HttpRequestException>(() => scraper.CollectAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CollectAsync_PageWithoutListing_Throws()
    {
        var scraper = CreateScraper(new FakeHandler(_ => Utf8("<html><body>Serviço indisponível</body></html>")));

        await Assert.ThrowsAsync<InvalidDataException>(() => scraper.CollectAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CollectAsync_AllEntriesSkipped_Throws()
    {
        var scraper = CreateScraper(new FakeHandler(_ => Utf8(Listing(Entry("Documento 1"), Entry("Documento 2")))));

        await Assert.ThrowsAsync<InvalidDataException>(() => scraper.CollectAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CollectAsync_OnlyOtherDocumentTypes_ReturnsEmptyWithoutThrowing()
    {
        var html = Listing(Entry("Nota Técnica CT-e 2026.004 v.1.00 - Publicada em 01/10/2026", "Adequação do CT-e"));
        var scraper = CreateScraper(new FakeHandler(_ => Utf8(html)));

        Assert.Empty(await scraper.CollectAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CollectAsync_PartialSkip_LogsWarning()
    {
        var html = Listing(Entry("Nota Técnica MDF-e 2026.004 v.1.00 - Publicada em 01/10/2026"), Entry("Documento 1"));
        var logger = new FakeLogger();
        var scraper = CreateScraper(new FakeHandler(_ => Utf8(html)), logger);

        Assert.Single(await scraper.CollectAsync(CancellationToken.None));
        Assert.Single(logger.Entries, e => e.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task CollectAsync_NoSkips_LogsNoWarning()
    {
        var logger = new FakeLogger();
        var scraper = CreateScraper(new FakeHandler(_ => Utf8(ValidListing)), logger);

        await scraper.CollectAsync(CancellationToken.None);

        Assert.DoesNotContain(logger.Entries, e => e.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task CollectForMaintenanceAsync_ExcludedAndDuplicates_DoNotCountAsSkipped()
    {
        var html = Listing(
            Entry("Nota Técnica MDF-e 2026.004 v.1.00 - Publicada em 01/10/2026"),
            Entry("Nota Técnica MDF-e 2026.004 v.1.00 - Publicada em 01/10/2026"),
            Entry("Nota Técnica CT-e 2026.001 v.1.00 - Publicada em 01/10/2026", "Adequação do CT-e"));
        var scraper = CreateScraper(new FakeHandler(_ => Utf8(html)));

        var result = await scraper.CollectForMaintenanceAsync(CancellationToken.None);

        Assert.Single(result.Publications);
        Assert.Equal(3, result.EntryCount);
        Assert.Equal(0, result.SkippedCount);
    }

    [Fact]
    public async Task CollectForMaintenanceAsync_PartialSkip_ReportsSkippedCount()
    {
        var html = Listing(Entry("Nota Técnica MDF-e 2026.004 v.1.00 - Publicada em 01/10/2026"), Entry("Documento 1"), Entry("Documento 2"));
        var scraper = CreateScraper(new FakeHandler(_ => Utf8(html)));

        var result = await scraper.CollectForMaintenanceAsync(CancellationToken.None);

        Assert.Equal((1, 3, 2), (result.Publications.Count, result.EntryCount, result.SkippedCount));
    }

    [Fact]
    public void CreatePrimaryHandler_EnablesCookiesAndRedirects()
    {
        using var handler = MdfePortalScraper.CreatePrimaryHandler();

        Assert.True(handler.UseCookies);
        Assert.NotNull(handler.CookieContainer);
        Assert.True(handler.AllowAutoRedirect);
    }

    [Fact]
    public void AddInfrastructure_RegistersMdfeScraper()
    {
        var services = new ServiceCollection();
        services.AddInfrastructure(new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();

        var scrapers = provider.GetServices<INoteSourceScraper>().ToList();

        Assert.Contains(scrapers, s => s is NfePortalScraper);
        Assert.Contains(scrapers, s => s is CtePortalScraper);
        Assert.Contains(scrapers, s => s is MdfePortalScraper);
    }

    [Fact]
    public void AddInfrastructure_BindsMinimumYearFromConfiguration_DefaultsTo2024()
    {
        var defaults = new ServiceCollection();
        defaults.AddInfrastructure(new ConfigurationBuilder().Build());
        using var defaultProvider = defaults.BuildServiceProvider();
        Assert.Equal(2024, defaultProvider.GetRequiredService<IOptions<MdfePortalOptions>>().Value.MinimumYear);

        var configured = new ServiceCollection();
        configured.AddInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Scrapers:Mdfe:MinimumYear"] = "2022" }).Build());
        using var configuredProvider = configured.BuildServiceProvider();
        Assert.Equal(2022, configuredProvider.GetRequiredService<IOptions<MdfePortalOptions>>().Value.MinimumYear);
    }

    [Fact]
    public async Task CollectForMaintenanceAsync_Ambiguous_CountsAsSkippedAndIsLogged()
    {
        var logger = new FakeLogger();
        var scraper = CreateScraper(new FakeHandler(_ => Utf8(Listing(
            Entry("Nota Técnica MDF-e 2026.004 v.1.00 - Publicada em 01/10/2026"),
            Entry("Nota Técnica 2026.005 v.1.00 - Publicada em 01/10/2026", "Sem tipo")))), logger);

        var result = await scraper.CollectForMaintenanceAsync(CancellationToken.None);

        Assert.Single(result.Publications);
        Assert.Equal(1, result.SkippedCount);
        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("2026.005"));
    }
}
