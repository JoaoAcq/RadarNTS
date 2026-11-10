using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Common;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Domain.Enums;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Pages.Notes;

// GET /notas com a Web real e o ITechnicalNoteQueryService trocado por um fake (sem banco)
public class NoteListPageIntegrationTests(SignedInWebApplicationFactory factory) : IClassFixture<SignedInWebApplicationFactory>
{
    private HttpClient CreateClient(ITechnicalNoteQueryService service) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped(_ => service))).CreateClient();

    private static PagedResult<TechnicalNoteListItemDto> Result() =>
        new([RadarTestData.Note("2025.002")], 1, 20, 1);

    [Fact]
    public async Task Get_ReturnsOkWithFormRowsAndCount()
    {
        HttpClient client = CreateClient(FakeTechnicalNoteQueryService.ForSearch(Result()));

        HttpResponseMessage response = await client.GetAsync("/notas");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Notas Técnicas", html);
        Assert.Contains("name=\"q\"", html);
        Assert.Contains("Mostrando 1–1 de 1 nota", html);
        Assert.Contains("NT 2025.002", html);
    }

    [Fact]
    public async Task Get_BindsQueryStringToTheSearchQuery()
    {
        var service = FakeTechnicalNoteQueryService.ForSearch(Result());
        HttpClient client = CreateClient(service);

        HttpResponseMessage response = await client.GetAsync("/notas?q=ficha&categoria=cte&impacto=alto&analise=concluida&ordem=numero&pagina=1");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ficha", service.LastSearch!.Text);
        Assert.Equal(["CTE"], service.LastSearch.CategoryCodes);
        Assert.Equal(ImpactLevel.High, service.LastSearch.Impact);
        Assert.Equal(AnalysisStatus.Completed, service.LastSearch.AnalysisStatus);
        Assert.Equal(TechnicalNoteOrder.Number, service.LastSearch.Order);
        Assert.Equal(SignedInWebApplicationFactory.UserId, service.LastSearch.UserId);
        Assert.Contains("Limpar filtros", html);
    }

    [Fact]
    public async Task Get_WhenServiceFails_StillReturnsOkWithFriendlyMessage()
    {
        HttpClient client = CreateClient(FakeTechnicalNoteQueryService.FailingSearch());

        HttpResponseMessage response = await client.GetAsync("/notas?q=x");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Não foi possível carregar", html);
        Assert.DoesNotContain("falha simulada", html);
    }
}
