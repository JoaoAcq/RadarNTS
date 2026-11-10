using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.Timeline;
using NtRadar.Domain.Enums;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Pages;

// GET /cronograma com a Web real e o ITimelineQueryService trocado por um fake (sem banco)
public class TimelinePageIntegrationTests(SignedInWebApplicationFactory factory) : IClassFixture<SignedInWebApplicationFactory>
{
    private HttpClient CreateClient(ITimelineQueryService service) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped(_ => service))).CreateClient();

    private static TimelineDto Dto() => new(
        new TimelineKpisDto(3, 1, 2, 1),
        [RadarTestData.Milestone(new DateOnly(2026, 11, 3), 26, MilestoneType.Production, "2025.002")],
        [],
        false,
        new DateOnly(2026, 10, 8));

    [Fact]
    public async Task Get_ReturnsOkWithPipelineKpisAndTimeline()
    {
        HttpClient client = CreateClient(new FakeTimelineQueryService(Dto()));

        HttpResponseMessage response = await client.GetAsync("/cronograma");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Cronograma fiscal", html);
        Assert.Contains("Desenvolvimento", html);
        Assert.Contains("Próximos 30 dias", html);
        Assert.Contains("Novembro 2026", html);
        Assert.Contains("Nota Técnica 2025.002 v1.00", html);
    }

    [Fact]
    public async Task Get_BindsQueryStringToTheTimelineQuery()
    {
        var service = new FakeTimelineQueryService(Dto());
        HttpClient client = CreateClient(service);

        HttpResponseMessage response = await client.GetAsync("/cronograma?categoria=cte&tipo=producao&periodo=ocorridos");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["CTE"], service.LastQuery!.CategoryCodes);
        Assert.Equal(MilestoneType.Production, service.LastQuery.Type);
        Assert.Equal(TimelinePeriod.Past, service.LastQuery.Period);
        Assert.Equal(SignedInWebApplicationFactory.UserId, service.LastQuery.UserId);
        Assert.Contains("aria-current=\"true\"", html);
    }

    [Fact]
    public async Task Get_WhenServiceFails_StillReturnsOkWithFriendlyMessage()
    {
        HttpClient client = CreateClient(FakeTimelineQueryService.Failing());

        HttpResponseMessage response = await client.GetAsync("/cronograma");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Cronograma fiscal", html);
        Assert.Contains("Não foi possível carregar", html);
    }
}
