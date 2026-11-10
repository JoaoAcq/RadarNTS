using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.Collection;

namespace NtRadar.Infrastructure.Scrapers.Nfe;

public static class NfePortalServiceCollectionExtensions
{
    // Registra o scraper do portal NF-e/NFC-e como cliente tipado (IHttpClientFactory) com cookies habilitados
    public static IServiceCollection AddNfePortalScraper(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<NfePortalOptions>().Bind(configuration.GetSection(NfePortalOptions.SectionName));

        services.AddHttpClient<NfePortalScraper>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(60);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; RadarNTS/1.0)");
                client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml");
            })
            .ConfigurePrimaryHttpMessageHandler(NfePortalScraper.CreatePrimaryHandler);

        services.AddTransient<INoteSourceScraper>(sp => sp.GetRequiredService<NfePortalScraper>());
        return services;
    }
}
