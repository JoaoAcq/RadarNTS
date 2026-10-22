using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace NtRadar.Infrastructure;

public static class DependencyInjection
{
    // Registra persistência, scrapers e provedor de IA
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        return services;
    }
}
