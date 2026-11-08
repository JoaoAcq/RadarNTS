using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.Collection;

namespace NtRadar.Infrastructure.Scrapers.Mdfe;

public static class MdfePortalServiceCollectionExtensions
{
    // Registra o scraper do portal MDF-e como cliente tipado (IHttpClientFactory) com cookies habilitados
    public static IServiceCollection AddMdfePortalScraper(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<MdfePortalOptions>().Bind(configuration.GetSection(MdfePortalOptions.SectionName));

        services.AddHttpClient<MdfePortalScraper>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(60);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; RadarNTS/1.0)");
                client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml");
            })
            .ConfigurePrimaryHttpMessageHandler(MdfePortalScraper.CreatePrimaryHandler);

        services.AddTransient<INoteSourceScraper>(sp => sp.GetRequiredService<MdfePortalScraper>());
        return services;
    }
}
