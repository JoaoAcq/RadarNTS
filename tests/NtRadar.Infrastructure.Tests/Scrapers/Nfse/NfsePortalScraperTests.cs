using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NtRadar.Application.Features.Collection;
using NtRadar.Infrastructure.Scrapers.Nfse;

namespace NtRadar.Infrastructure.Tests.Scrapers.Nfse;

public sealed class NfsePortalScraperTests
{
    private const string RtcUrl = "https://www.gov.br/nfse/pt-br/biblioteca/documentacao-tecnica/rtc/folder_summary_view";

    private const string RtcPage2Url = "https://www.gov.br/nfse/pt-br/biblioteca/documentacao-tecnica/rtc/folder_summary_view?b_start:int=20";

    private const string RestrictedUrl = "https://www.gov.br/nfse/pt-br/biblioteca/documentacao-tecnica/producao-restrita/folder_summary_view";

    private const string ViaUrl = "https://www.gov.br/nfse/pt-br/nfs-e-via/documentacao-tecnica/notas-tecnicas/folder_summary_view";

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

    private sealed class FakeLogger : ILogger<NfsePortalScraper>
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

    private static string LoadFixture(string name)
    {
        return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Scrapers", "Fixtures", name));
    }

    private static HttpResponseMessage Html(string html)
    {
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(html));
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/html") { CharSet = "utf-8" };
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    private static HttpResponseMessage FixtureFor(HttpRequestMessage request)
    {
        return request.RequestUri!.AbsoluteUri switch
        {
            RtcUrl => Html(LoadFixture("nfse-rtc-summary.html")),
            RtcPage2Url => Html(LoadFixture("nfse-rtc-summary-p2.html")),
            RestrictedUrl => Html(LoadFixture("nfse-producao-restrita-summary.html")),
            ViaUrl => Html(LoadFixture("nfse-via-summary.html")),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        };
    }

    private static NfsePortalScraper CreateScraper(FakeHandler handler, FakeLogger? logger = null, NfsePortalOptions? options = null)
    {
        return new NfsePortalScraper(new HttpClient(handler), Options.Create(options ?? new NfsePortalOptions()), logger ?? new FakeLogger());
    }

    [Fact]
    public void Identity_IsNfsePortal()
    {
        var scraper = CreateScraper(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));

        Assert.Equal("nfse-portal", scraper.SourceName);
        Assert.Equal("NFSE", scraper.CategoryCode);
    }

    [Fact]
    public void Options_Defaults()
    {
        var options = new NfsePortalOptions();

        Assert.Equal(2024, options.MinimumYear);
        Assert.Equal([RtcUrl, RestrictedUrl, ViaUrl], options.GetFolderUrls().Select(u => u.AbsoluteUri).ToArray());
    }

    [Fact]
    public async Task CollectAsync_ReadsAllFoldersAndPages()
    {
        var handler = new FakeHandler(FixtureFor);

        var result = await CreateScraper(handler).CollectAsync(CancellationToken.None);

        Assert.Equal(14, result.Count);
        Assert.Equal([RtcUrl, RtcPage2Url, RestrictedUrl, ViaUrl], handler.Requests.Select(r => r.RequestUri!.AbsoluteUri).ToArray());
        Assert.All(handler.Requests, r => Assert.Equal(HttpMethod.Get, r.Method));
    }

    [Fact]
    public async Task CollectAsync_UsesConfiguredMinimumYear()
    {
        var scraper = CreateScraper(new FakeHandler(FixtureFor), options: new NfsePortalOptions { MinimumYear = 2026 });

        var result = await scraper.CollectAsync(CancellationToken.None);

        // 2026: 009 v1.01, 008 v1.02, 008, 007, 006, 006 v1.00, 010 v1.00 e 009 v1.0 (se de 2026)
        Assert.All(result, p => Assert.True(p.PublishedOn.Year >= 2026));
        Assert.True(result.Count >= 7);
    }

    [Fact]
    public async Task CollectAsync_UsesConfiguredFolders()
    {
        var handler = new FakeHandler(FixtureFor);
        var scraper = CreateScraper(handler, options: new NfsePortalOptions { Folders = [ViaUrl] });

        var result = await scraper.CollectAsync(CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.Equal(ViaUrl, Assert.Single(handler.Requests).RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task CollectForMaintenance_ReportsCounts()
    {
        var result = await CreateScraper(new FakeHandler(FixtureFor)).CollectForMaintenanceAsync(CancellationToken.None);

        Assert.Equal(39, result.EntryCount);
        Assert.Equal(0, result.SkippedCount);
        Assert.Equal(14, result.Publications.Count);
    }

    [Fact]
    public async Task CollectForMaintenance_NoteWithoutFile_CountsAsSkipped()
    {
        const string page = "<html><body><div id=\"content-core\"><article class=\"tileItem\"><h2><a class=\"summary url\" "
            + "href=\"https://www.gov.br/nfse/x/nota-016/view\" title=\"Document\">Nota Técnica SE/CGNFS-e nº 016, de 2 de março de 2026</a></h2></article>"
            + "<article class=\"tileItem\"><h2><a class=\"summary url\" href=\"https://www.gov.br/nfse/x/nt-017.pdf/view\" title=\"File\">"
            + "Nota Técnica SE/CGNFS-e nº 017, de 2 de abril de 2026</a></h2></article></div></body></html>";
        var scraper = CreateScraper(new FakeHandler(_ => Html(page)), options: new NfsePortalOptions { Folders = [ViaUrl] });

        var result = await scraper.CollectForMaintenanceAsync(CancellationToken.None);

        Assert.Equal((2, 1), (result.EntryCount, result.SkippedCount));
        Assert.Single(result.Publications);
    }

    [Fact]
    public async Task CollectAsync_SkippedItems_AreLogged()
    {
        const string page = "<html><body><div id=\"content-core\"><article class=\"tileItem\"><h2><a class=\"summary url\" "
            + "href=\"https://www.gov.br/nfse/x/nota-016/view\" title=\"Document\">Nota Técnica SE/CGNFS-e nº 016, de 2 de março de 2026</a></h2></article>"
            + "<article class=\"tileItem\"><h2><a class=\"summary url\" href=\"https://www.gov.br/nfse/x/nt-017.pdf/view\" title=\"File\">"
            + "Nota Técnica SE/CGNFS-e nº 017, de 2 de abril de 2026</a></h2></article></div></body></html>";
        var logger = new FakeLogger();
        var scraper = CreateScraper(new FakeHandler(_ => Html(page)), logger, new NfsePortalOptions { Folders = [ViaUrl] });

        await scraper.CollectAsync(CancellationToken.None);

        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task CollectAsync_HttpFailure_Throws()
    {
        var scraper = CreateScraper(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)));

        await Assert.ThrowsAsync<HttpRequestException>(() => scraper.CollectAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CollectAsync_SecondFolderFails_Throws()
    {
        var handler = new FakeHandler(request => request.RequestUri!.AbsoluteUri == RestrictedUrl
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : FixtureFor(request));
        var scraper = CreateScraper(handler);

        await Assert.ThrowsAsync<HttpRequestException>(() => scraper.CollectAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CollectAsync_PageWithoutListing_Throws()
    {
        var scraper = CreateScraper(new FakeHandler(_ => Html("<html><body><p>Manutenção</p></body></html>")));

        await Assert.ThrowsAsync<InvalidDataException>(() => scraper.CollectAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CollectAsync_OnlyUnreadableNotes_Throws()
    {
        const string page = "<html><body><div id=\"content-core\"><article class=\"tileItem\"><h2><a class=\"summary url\" "
            + "href=\"https://www.gov.br/nfse/x/nota/view\" title=\"File\">Nota Técnica sem número</a></h2></article></div></body></html>";
        var scraper = CreateScraper(new FakeHandler(_ => Html(page)), options: new NfsePortalOptions { Folders = [ViaUrl] });

        await Assert.ThrowsAsync<InvalidDataException>(() => scraper.CollectAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CollectAsync_PaginationLoop_StopsAtVisitedPage()
    {
        const string page = "<html><body><div id=\"content-core\"></div><ul class=\"listingBar\"><li><a class=\"proximo\" "
            + "href=\"" + ViaUrl + "\">Próximo</a></li></ul></body></html>";
        var handler = new FakeHandler(_ => Html(page));
        var scraper = CreateScraper(handler, options: new NfsePortalOptions { Folders = [ViaUrl] });

        var result = await scraper.CollectAsync(CancellationToken.None);

        Assert.Empty(result);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task CollectAsync_PaginationToOtherHost_IsNotFollowed()
    {
        const string page = "<html><body><div id=\"content-core\"></div><ul class=\"listingBar\"><li><a class=\"proximo\" "
            + "href=\"https://evil.example.com/next\">Próximo</a></li></ul></body></html>";
        var handler = new FakeHandler(_ => Html(page));
        var scraper = CreateScraper(handler, options: new NfsePortalOptions { Folders = [ViaUrl] });

        await scraper.CollectAsync(CancellationToken.None);

        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task CollectAsync_InvalidConfiguredFolder_Throws()
    {
        var scraper = CreateScraper(new FakeHandler(FixtureFor), options: new NfsePortalOptions { Folders = ["não é uma url"] });

        await Assert.ThrowsAsync<InvalidOperationException>(() => scraper.CollectAsync(CancellationToken.None));
    }

    [Fact]
    public void DependencyInjection_RegistersScraperAsNoteSource_AndBindsOptions()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Scrapers:Nfse:MinimumYear"] = "2025",
                ["Scrapers:Nfse:Folders:0"] = ViaUrl,
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddNfsePortalScraper(configuration);
        using var provider = services.BuildServiceProvider();

        var scrapers = provider.GetServices<INoteSourceScraper>().ToList();
        var options = provider.GetRequiredService<IOptions<NfsePortalOptions>>().Value;

        Assert.Contains(scrapers, s => s is NfsePortalScraper);
        Assert.Equal(2025, options.MinimumYear);
        Assert.Equal([ViaUrl], options.GetFolderUrls().Select(u => u.AbsoluteUri).ToArray());
    }
}
