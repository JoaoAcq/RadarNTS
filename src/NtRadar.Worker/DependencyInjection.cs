using Microsoft.Extensions.DependencyInjection;

namespace NtRadar.Worker;

public static class DependencyInjection
{
    // Registra os BackgroundServices de coleta e análise (embutidos na Web por enquanto)
    public static IServiceCollection AddWorker(this IServiceCollection services)
    {
        return services;
    }
}
