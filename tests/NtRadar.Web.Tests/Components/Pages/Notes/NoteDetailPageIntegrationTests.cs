using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Pages.Notes;

// GET /notas/{id} com a Web real e o ITechnicalNoteQueryService trocado por um fake (sem banco)
public class NoteDetailPageIntegrationTests(RadarWebApplicationFactory factory) : IClassFixture<RadarWebApplicationFactory>
{
    private HttpClient CreateClient(ITechnicalNoteQueryService service) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped(_ => service))).CreateClient();

    [Fact]
    public async Task Get_KnownNote_ReturnsOkWithHeaderDatesAndTabs()
    {
        HttpClient client = CreateClient(new FakeTechnicalNoteQueryService(NoteDetailTestData.Detail()));

        HttpResponseMessage response = await client.GetAsync($"/notas/{NoteDetailTestData.NoteId}");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Nota Técnica 2026.004 v1.10", html);
        Assert.Contains("Abrir PDF", html);
        Assert.Contains("Resumo executivo", html);
        Assert.Contains("Análise para desenvolvedores", html);
        Assert.Contains("13/10/2026", html);
        // Anônimo: nenhuma ação de revisão
        Assert.DoesNotContain("Promover", html);
        Assert.DoesNotContain("Concluir revisão", html);
    }

    [Fact]
    public async Task Get_DevTab_RendersChanges()
    {
        HttpClient client = CreateClient(new FakeTechnicalNoteQueryService(NoteDetailTestData.Detail()));

        HttpResponseMessage response = await client.GetAsync($"/notas/{NoteDetailTestData.NoteId}?aba=dev");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("vTotTrib", html);
    }

    [Fact]
    public async Task Get_UnknownNote_Returns404()
    {
        HttpClient client = CreateClient(new FakeTechnicalNoteQueryService((TechnicalNoteDetailDto?)null));

        HttpResponseMessage response = await client.GetAsync($"/notas/{Guid.NewGuid()}");

        // O corpo vem da página global /not-found (UseStatusCodePagesWithReExecute); aqui importa o status 404
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Get_NonGuidId_Returns404()
    {
        HttpClient client = CreateClient(new FakeTechnicalNoteQueryService(NoteDetailTestData.Detail()));

        HttpResponseMessage response = await client.GetAsync("/notas/abc");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Get_WhenServiceFails_StillReturnsOkWithFriendlyMessage()
    {
        HttpClient client = CreateClient(FakeTechnicalNoteQueryService.Failing());

        HttpResponseMessage response = await client.GetAsync($"/notas/{NoteDetailTestData.NoteId}");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Não foi possível carregar", html);
        Assert.DoesNotContain("falha simulada", html);
    }
}
