using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Pages;

// Estados globais (T-406): 404, página de erro e aviso de reconexão, com a Web real
public class GlobalStatesIntegrationTests(SignedInWebApplicationFactory factory) : IClassFixture<SignedInWebApplicationFactory>
{
    [Theory]
    [InlineData("/not-found")]
    [InlineData("/rota-que-nao-existe")]
    public async Task NotFound_Returns404WithPortuguesePage(string path)
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync(path);
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("Página não encontrada", html);
        Assert.Contains("href=\"/\"", html);
        Assert.Contains("href=\"/notas\"", html);
        Assert.DoesNotContain("Sorry, the content", html);
    }

    [Fact]
    public async Task UnknownNote_Returns404WithTheSameGlobalPage()
    {
        HttpClient client = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped<ITechnicalNoteQueryService>(_ => new FakeTechnicalNoteQueryService((TechnicalNoteDetailDto?)null))))
            .CreateClient();

        HttpResponseMessage response = await client.GetAsync($"/notas/{Guid.NewGuid()}");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("Página não encontrada", html);
        Assert.Contains("Ir para o Radar", html);
    }

    [Fact]
    public async Task ErrorPage_InProduction_IsPortugueseWithoutDetails()
    {
        using var production = new ProductionWebApplicationFactory();
        HttpClient client = production.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync("/Error"));

        Assert.Contains("Algo deu errado", html);
        Assert.DoesNotContain("ID da requisição", html);
        Assert.DoesNotContain("Request ID", html);
        Assert.DoesNotContain("Development", html);
        Assert.DoesNotContain("Exception", html);
    }

    [Fact]
    public async Task ErrorPage_InDevelopment_KeepsRequestId()
    {
        HttpClient client = factory.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync("/Error"));

        Assert.Contains("Algo deu errado", html);
        Assert.Contains("ID da requisição", html);
    }

    [Fact]
    public async Task ReconnectModalAndErrorBar_AreInPortuguese()
    {
        HttpClient client = factory.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync("/"));

        Assert.Contains("Reconectando ao servidor", html);
        Assert.Contains("Nova tentativa em", html);
        Assert.Contains("Tentar novamente", html);
        Assert.Contains("A sessão foi pausada pelo servidor.", html);
        Assert.Contains("Retomar", html);
        Assert.Contains("Ocorreu um erro inesperado.", html);
        Assert.Contains("Recarregar", html);
        Assert.DoesNotContain("Rejoining", html);
        Assert.DoesNotContain("Failed to", html);
    }
}
