using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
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

    private static TechnicalNoteDetailDto ReviewDetail() => NoteDetailTestData.Detail(
        requiresReview: true,
        content: NoteDetailTestData.Content(unverified: [NoteDetailTestData.Unverified()]));

    // Marcador de componente interativo do Blazor: <!--Blazor:{"type":"server",...}-->
    private static readonly Regex ServerMarker = new(@"<!--Blazor:\{[^>]*""type"":""server""", RegexOptions.Compiled);

    [Fact]
    public async Task Get_Anonymous_WithReviewPending_HasNoInteractiveServerComponent()
    {
        HttpClient client = CreateClient(new FakeTechnicalNoteQueryService(ReviewDetail()));

        HttpResponseMessage response = await client.GetAsync($"/notas/{NoteDetailTestData.NoteId}");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Datas em revisão", html);
        Assert.DoesNotContain("Marco que a IA não comprovou no PDF.", html);
        Assert.DoesNotContain("<!--Blazor:", html);
        Assert.DoesNotMatch(ServerMarker, html);
        Assert.DoesNotContain("Promover", html);
        Assert.DoesNotContain("Concluir revisão", html);
    }

    [Fact]
    public async Task Get_Authenticated_WithReviewPending_HasInteractiveServerComponent()
    {
        using var authFactory = new AuthWebApplicationFactory();
        (HttpClient signedIn, _) = await AccountFlow.CreateSignedInClientAsync(authFactory);
        signedIn.Dispose();

        // O cliente da factory derivada (com o fake) precisa do cookie: refaz o login nela
        using WebApplicationFactory<Program> withFake = authFactory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddScoped<ITechnicalNoteQueryService>(_ => new FakeTechnicalNoteQueryService(ReviewDetail()))));
        (HttpClient client, _) = await AccountFlow.CreateSignedInClientAsync(withFake);
        using (client)
        {
            HttpResponseMessage response = await client.GetAsync($"/notas/{NoteDetailTestData.NoteId}");
            string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Matches(ServerMarker, html);
            Assert.Contains("Concluir revisão", html);
            Assert.Contains("Promover", html);
        }
    }

    [Fact]
    public async Task Get_Anonymous_HasNoTrackingCard()
    {
        HttpClient client = CreateClient(new FakeTechnicalNoteQueryService(NoteDetailTestData.Detail()));

        HttpResponseMessage response = await client.GetAsync($"/notas/{NoteDetailTestData.NoteId}");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("Meu acompanhamento", html);
        Assert.DoesNotContain("tracking-status", html);
    }

    [Fact]
    public async Task Get_Authenticated_HasTrackingIslandAsInteractiveServerComponent()
    {
        TechnicalNoteDetailDto detail = NoteDetailTestData.Detail(
            tracking: new PersonalTrackingDto(NtRadar.Domain.Enums.TrackingStatus.Implemented, true, []));
        using var authFactory = new AuthWebApplicationFactory();
        using WebApplicationFactory<Program> withFake = authFactory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddScoped<ITechnicalNoteQueryService>(_ => new FakeTechnicalNoteQueryService(detail))));
        (HttpClient client, _) = await AccountFlow.CreateSignedInClientAsync(withFake);
        using (client)
        {
            HttpResponseMessage response = await client.GetAsync($"/notas/{NoteDetailTestData.NoteId}");
            string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Matches(ServerMarker, html);
            Assert.Contains("Meu acompanhamento", html);
            Assert.Contains("Visível só para você", html);
            Assert.Contains("Implementada", html);
        }
    }

    [Fact]
    public async Task Get_Authenticated_ShowsAnnotationComposerAndOnlyTheirOwnAnnotations()
    {
        // O fake devolve, para cada usuário, só as anotações dele (como a consulta real filtrada por UserId)
        FakeTechnicalNoteQueryService fake = new((TechnicalNoteDetailDto?)null)
        {
            ByUser = userId => NoteDetailTestData.Detail(tracking: new PersonalTrackingDto(
                NtRadar.Domain.Enums.TrackingStatus.NotStarted, true,
                [new AnnotationDto(Guid.NewGuid(), $"segredo-do-usuario-{userId}", DateTimeOffset.UtcNow.AddMinutes(-5))]))
        };
        using var authFactory = new AuthWebApplicationFactory();
        using WebApplicationFactory<Program> withFake = authFactory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddScoped<ITechnicalNoteQueryService>(_ => fake)));

        (HttpClient clientA, _) = await AccountFlow.CreateSignedInClientAsync(withFake);
        (HttpClient clientB, _) = await AccountFlow.CreateSignedInClientAsync(withFake);
        using (clientA)
        using (clientB)
        {
            string htmlA = WebUtility.HtmlDecode(await clientA.GetStringAsync($"/notas/{NoteDetailTestData.NoteId}"));
            Guid userA = fake.LastUserId!.Value;
            string htmlB = WebUtility.HtmlDecode(await clientB.GetStringAsync($"/notas/{NoteDetailTestData.NoteId}"));
            Guid userB = fake.LastUserId!.Value;

            Assert.NotEqual(userA, userB);
            Assert.Contains("Nova anotação", htmlA);
            Assert.Contains("Salvar anotação", htmlA);
            Assert.Contains($"segredo-do-usuario-{userA}", htmlA);
            Assert.DoesNotContain($"segredo-do-usuario-{userB}", htmlA);
            Assert.Contains($"segredo-do-usuario-{userB}", htmlB);
            Assert.DoesNotContain($"segredo-do-usuario-{userA}", htmlB);
        }
    }

    [Fact]
    public async Task Get_Anonymous_HasNoAnnotationComposerNorAnnotations()
    {
        HttpClient client = CreateClient(new FakeTechnicalNoteQueryService(NoteDetailTestData.Detail(
            tracking: new PersonalTrackingDto(NtRadar.Domain.Enums.TrackingStatus.NotStarted, true,
                [new AnnotationDto(Guid.NewGuid(), "anotação que o anônimo não pode ver", DateTimeOffset.UtcNow)]))));

        string html = WebUtility.HtmlDecode(await client.GetStringAsync($"/notas/{NoteDetailTestData.NoteId}"));

        Assert.DoesNotContain("Nova anotação", html);
        Assert.DoesNotContain("Salvar anotação", html);
        Assert.DoesNotContain("anotação que o anônimo não pode ver", html);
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
