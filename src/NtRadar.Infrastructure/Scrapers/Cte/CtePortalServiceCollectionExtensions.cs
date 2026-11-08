using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.Collection;

namespace NtRadar.Infrastructure.Scrapers.Cte;

public static class CtePortalServiceCollectionExtensions
{
    // Registra o scraper do portal CT-e como cliente tipado (IHttpClientFactory) com cookies habilitados
    public static IServiceCollection AddCtePortalScraper(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CtePortalOptions>().Bind(configuration.GetSection(CtePortalOptions.SectionName));

        services.AddHttpClient<CtePortalScraper>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(60);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; RadarNTS/1.0)");
                client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml");
            })
            .ConfigurePrimaryHttpMessageHandler(CtePortalScraper.CreatePrimaryHandler);

        services.AddTransient<INoteSourceScraper>(sp => sp.GetRequiredService<CtePortalScraper>());
        return services;
    }
}
