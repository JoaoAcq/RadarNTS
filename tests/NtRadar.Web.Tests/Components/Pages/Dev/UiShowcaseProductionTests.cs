using System.Net;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Pages.Dev;

// Guia de estilo (/_ui): não existe em Production
public class UiShowcaseProductionTests(ProductionWebApplicationFactory factory) : IClassFixture<ProductionWebApplicationFactory>
{
    [Fact]
    public async Task Production_ReturnsNotFound()
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/_ui");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain("Guia de estilo", html);
    }

    [Fact]
    public async Task Production_OtherPagesStillWork()
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
