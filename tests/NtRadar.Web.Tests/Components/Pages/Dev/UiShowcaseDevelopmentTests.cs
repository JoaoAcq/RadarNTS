using System.Net;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Pages.Dev;

// Guia de estilo (/_ui): existe em Development, com os dois temas
public class UiShowcaseDevelopmentTests(RadarWebApplicationFactory factory) : IClassFixture<RadarWebApplicationFactory>
{
    [Fact]
    public async Task Development_ReturnsShowcaseInBothThemes()
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/_ui");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Guia de estilo", html);
        Assert.Contains("data-theme=\"light\"", html);
        Assert.Contains("data-theme=\"dark\"", html);
    }
}
