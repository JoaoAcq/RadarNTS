using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace NtRadar.Infrastructure.Persistence.Seed;

public static class DevelopmentDataSeederExtensions
{
    // Semeia os dados fictícios de desenvolvimento (F-04) num escopo próprio e devolve quantas NTs foram inseridas
    // (0 quando já estavam lá). A Web chama só em Development, depois de aplicar as migrations; por segurança, recusa
    // rodar quando o IHostEnvironment não está registrado ou não é Development
    public static async Task<int> SeedDevelopmentDataAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Falha fechada: sem IHostEnvironment registrado (GetRequiredService lança) o seed não roda
        IHostEnvironment environment = services.GetRequiredService<IHostEnvironment>();
        if (!environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                $"O seed de desenvolvimento só roda em Development (ambiente atual: {environment.EnvironmentName}).");
        }

        await using AsyncServiceScope scope = services.CreateAsyncScope();
        NtRadarDbContext context = scope.ServiceProvider.GetRequiredService<NtRadarDbContext>();
        TimeProvider timeProvider = scope.ServiceProvider.GetService<TimeProvider>() ?? TimeProvider.System;

        return await new DevelopmentDataSeeder(context, timeProvider).SeedAsync(cancellationToken);
    }
}
