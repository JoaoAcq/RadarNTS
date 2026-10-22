using Microsoft.Extensions.DependencyInjection;

namespace NtRadar.Application;

public static class DependencyInjection
{
    // Registra os serviços da camada Application
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        return services;
    }
}
