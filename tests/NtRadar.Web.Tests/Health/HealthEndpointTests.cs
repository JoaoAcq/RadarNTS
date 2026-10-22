using System.Net;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Health;

// Smoke test: a aplicação sobe e o /health responde 200
public class HealthEndpointTests(RadarWebApplicationFactory factory) : IClassFixture<RadarWebApplicationFactory>
{
    [Fact]
    public async Task Health_ReturnsOk()
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
