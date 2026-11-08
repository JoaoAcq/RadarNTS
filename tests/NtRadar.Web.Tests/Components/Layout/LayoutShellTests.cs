using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Layout;

// Layout renderizado pelo servidor (SSR): pontos de referência, link "Pular para o conteúdo",
// menu lateral + barra inferior no HTML e páginas provisórias de Notas e Cronograma
public class LayoutShellTests(RadarWebApplicationFactory factory) : IClassFixture<RadarWebApplicationFactory>
{
    [Fact]
    public async Task SkipLink_IsFirstFocusableAndTargetsMain()
    {
        IHtmlDocument document = await GetDocumentAsync("/");

        IElement first = document.Body!.QuerySelector("a[href], button, input, summary")!;
        Assert.Equal("Pular para o conteúdo", first.TextContent.Trim());
        Assert.Contains("skip-link", first.ClassList);
        Assert.EndsWith("#conteudo", first.GetAttribute("href"));

        IElement main = Assert.Single(document.QuerySelectorAll("main"));
        Assert.Equal("conteudo", main.Id);
        Assert.Equal("-1", main.GetAttribute("tabindex"));
    }

    [Fact]
    public async Task SkipLink_StaysOnCurrentPage()
    {
        // Com <base href="/">, um "#conteudo" sozinho levaria para a home; o link precisa incluir o caminho atual
        IHtmlDocument document = await GetDocumentAsync("/cronograma");

        Assert.Equal("cronograma#conteudo", document.QuerySelector("a.skip-link")!.GetAttribute("href"));
    }

    [Fact]
    public async Task Landmarks_HeaderNavsAndMain()
    {
        IHtmlDocument document = await GetDocumentAsync("/");

        Assert.Single(document.QuerySelectorAll("header.top-bar"));
        Assert.NotNull(document.QuerySelector("nav[aria-label='Menu principal']"));
        Assert.NotNull(document.QuerySelector("nav[aria-label='Navegação inferior']"));
        Assert.NotNull(document.QuerySelector("header.top-bar .collection-status"));
    }

    [Theory]
    [InlineData("/", "")]
    [InlineData("/notas", "notas")]
    [InlineData("/cronograma", "cronograma")]
    public async Task AriaCurrent_FollowsRouteInBothNavs(string path, string activeHref)
    {
        IHtmlDocument document = await GetDocumentAsync(path);

        IElement side = Assert.Single(document.QuerySelectorAll(".side-nav [aria-current='page']"));
        IElement bottom = Assert.Single(document.QuerySelectorAll(".bottom-nav [aria-current='page']"));
        Assert.Equal(activeHref, side.GetAttribute("href"));
        Assert.Equal(activeHref, bottom.GetAttribute("href"));
    }

    [Fact]
    public async Task BottomNav_IsInMarkupWithLabels()
    {
        IHtmlDocument document = await GetDocumentAsync("/");

        Assert.Equal(
            ["Visão geral", "Notas", "Cronograma", "Perfil"],
            document.QuerySelectorAll(".bottom-nav .bottom-nav__label").Select(label => label.TextContent.Trim()));
    }

    [Fact]
    public async Task CollectionStatus_DefaultsToUnknown()
    {
        IHtmlDocument document = await GetDocumentAsync("/");

        Assert.Equal("unknown", document.QuerySelector(".collection-status")!.GetAttribute("data-health"));
    }

    [Fact]
    public async Task Main_HasPageTransitionClass()
    {
        IHtmlDocument document = await GetDocumentAsync("/");

        Assert.Contains("page-enter", document.QuerySelector("main")!.ClassList);
    }

    [Theory]
    [InlineData("/notas", "Notas Técnicas")]
    [InlineData("/cronograma", "Cronograma")]
    public async Task PlaceholderPages_ShowHeaderAndEmptyState(string path, string title)
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync(path);
        IHtmlDocument document = new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(title, document.QuerySelector("main h1")!.TextContent.Trim());
        Assert.Contains("em construção", document.QuerySelector("main .empty-state")!.TextContent);
    }

    private async Task<IHtmlDocument> GetDocumentAsync(string path)
    {
        HttpClient client = factory.CreateClient();
        return new HtmlParser().ParseDocument(await client.GetStringAsync(path));
    }
}
