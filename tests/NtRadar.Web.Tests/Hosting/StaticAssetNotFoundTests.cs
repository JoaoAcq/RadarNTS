using System.Net;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Hosting;

// Arquivo estático ausente (ex.: fonte ainda não adicionada) responde 404 simples, sem renderizar a página NotFound
public class StaticAssetNotFoundTests(RadarWebApplicationFactory factory) : IClassFixture<RadarWebApplicationFactory>
{
    [Theory]
    [InlineData("/fonts/missing.woff2")]
    [InlineData("/fonts/plus-jakarta-sans-variable-nao-existe.woff2")]
    [InlineData("/imagens/logo-nao-existe.png")]
    public async Task MissingStaticFile_ReturnsPlainNotFound(string path)
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync(path);
        string body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain("<html", body, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual("text/html", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task MissingPage_StillRendersNotFoundPage()
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/pagina-que-nao-existe");
        string body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("<html", body, StringComparison.OrdinalIgnoreCase);
    }
}
