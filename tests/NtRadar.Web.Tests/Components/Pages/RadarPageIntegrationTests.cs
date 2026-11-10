using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.Radar;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Pages;

// GET / com a Web real e o IRadarQueryService trocado por um fake (sem banco)
public class RadarPageIntegrationTests(SignedInWebApplicationFactory factory) : IClassFixture<SignedInWebApplicationFactory>
{
    private HttpClient CreateClient(IRadarQueryService service) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped(_ => service))).CreateClient();

    [Fact]
    public async Task Get_ReturnsOkWithKpisStripAndCards()
    {
        RadarSummaryDto summary = RadarTestData.Summary(
            recent: [RadarTestData.Note(number: "2026.004")],
            upcoming: [RadarTestData.Milestone(new DateOnly(2026, 10, 13), 5)]);
        HttpClient client = CreateClient(new FakeRadarQueryService(summary));

        HttpResponseMessage response = await client.GetAsync("/");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Radar de atualizações", html);
        Assert.Contains("Prazos em 30 dias", html);
        Assert.Contains("Próximos marcos", html);
        Assert.Contains("Nota Técnica 2026.004 v1.00", html);
    }

    [Fact]
    public async Task Get_WhenServiceFails_StillReturnsOkWithFriendlyMessage()
    {
        HttpClient client = CreateClient(FakeRadarQueryService.Failing());

        HttpResponseMessage response = await client.GetAsync("/");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Radar de atualizações", html);
        Assert.Contains("Não foi possível carregar", html);
    }
}
