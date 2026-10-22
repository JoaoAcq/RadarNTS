using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NtRadar.Worker.Collection;

namespace NtRadar.Worker;

public static class DependencyInjection
{
    // Mesmo nome usado pela persistência (ConnectionStrings:Default); o Worker não referencia a Infrastructure
    private const string ConnectionStringName = "Default";

    // Registra os BackgroundServices de coleta e análise (embutidos na Web até a Fase 6, D-08)
    // A coleta usa o ICollectionService da Application (AddApplication) e os scrapers/downloader da Infrastructure
    public static IServiceCollection AddWorker(this IServiceCollection services)
    {
        services.AddOptions<CollectorOptions>()
            .BindConfiguration(CollectorOptions.SectionName)
            .PostConfigure<IConfiguration>((options, configuration) =>
                options.Enabled ??= !string.IsNullOrWhiteSpace(configuration.GetConnectionString(ConnectionStringName)))
            .Validate(options => options.Interval > TimeSpan.Zero, "Collector:Interval deve ser maior que zero.")
            .Validate(options => options.FullSweepInterval > TimeSpan.Zero, "Collector:FullSweepInterval deve ser maior que zero.")
            .Validate(options => options.InitialDelay >= TimeSpan.Zero, "Collector:InitialDelay não pode ser negativo.")
            .Validate(
                options => options.InitialDelay < options.Interval,
                "Collector:InitialDelay deve ser menor que Collector:Interval (senão o primeiro tick dispara logo após a primeira execução).")
            .Validate(options => options.SourceTimeout > TimeSpan.Zero, "Collector:SourceTimeout deve ser maior que zero.")
            .Validate(options => options.PdfTimeout > TimeSpan.Zero, "Collector:PdfTimeout deve ser maior que zero.")
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.AddHostedService<CollectionWorker>();

        return services;
    }
}
