using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace NtRadar.Web.Tests.Health;

// Smoke test: a aplicação sobe e o /health responde 200
public class HealthEndpointTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task Health_ReturnsOk()
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
