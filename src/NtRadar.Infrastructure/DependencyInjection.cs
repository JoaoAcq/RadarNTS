using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Infrastructure.Scrapers.Nfe;

namespace NtRadar.Infrastructure;

public static class DependencyInjection
{
    // Registra persistência, scrapers e provedor de IA
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Scrapers: um por fonte, isolados entre si
        services.AddNfePortalScraper();

        return services;
    }
}
