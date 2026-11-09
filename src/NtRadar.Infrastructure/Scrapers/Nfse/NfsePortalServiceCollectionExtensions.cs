using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.Collection;

namespace NtRadar.Infrastructure.Scrapers.Nfse;

public static class NfsePortalServiceCollectionExtensions
{
    // Registra o scraper da NFS-e Nacional como cliente tipado (IHttpClientFactory)
    public static IServiceCollection AddNfsePortalScraper(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<NfsePortalOptions>().Bind(configuration.GetSection(NfsePortalOptions.SectionName));

        services.AddHttpClient<NfsePortalScraper>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(60);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; RadarNTS/1.0)");
                client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml");
            })
            .ConfigurePrimaryHttpMessageHandler(NfsePortalScraper.CreatePrimaryHandler);

        services.AddTransient<INoteSourceScraper>(sp => sp.GetRequiredService<NfsePortalScraper>());
        return services;
    }
}
