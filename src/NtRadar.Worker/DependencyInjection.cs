using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NtRadar.Worker.Analysis;
using NtRadar.Worker.Collection;

namespace NtRadar.Worker;

public static class DependencyInjection
{
    // Mesmo nome usado pela persistência (ConnectionStrings:Default); o Worker não referencia a Infrastructure
    private const string ConnectionStringName = "Default";

    // Mesma chave lida pelo analisador da Infrastructure (NoteAnalyzerOptions); só a presença importa, o valor nunca é lido aqui
    private const string AnalyzerApiKeyKey = "NoteAnalyzer:ApiKey";

    // Registra os BackgroundServices de coleta e análise. Hospedados na Web (dev local) ou no NtRadar.Worker.Host (Docker, D-08)
    // runCollectionWorker=false registra só as opções (a Web no Docker não executa a coleta)
    // A coleta usa o ICollectionService da Application (AddApplication) e os scrapers/downloader da Infrastructure
    public static IServiceCollection AddWorker(this IServiceCollection services, bool runCollectionWorker = true)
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

        // Análise por IA (T-303): roda depois de cada coleta, só com Analyzer:Enabled (padrão: há chave do analisador)
        services.AddOptions<AnalyzerOptions>()
            .BindConfiguration(AnalyzerOptions.SectionName)
            .PostConfigure<IConfiguration>((options, configuration) =>
                options.Enabled ??= !string.IsNullOrWhiteSpace(configuration[AnalyzerApiKeyKey]))
            .Validate(options => options.MaxVersionsPerRun > 0, "Analyzer:MaxVersionsPerRun deve ser maior que zero.")
            .Validate(options => options.StuckAfter > TimeSpan.Zero, "Analyzer:StuckAfter deve ser maior que zero.")
            .Validate(options => options.MaxAttempts > 0, "Analyzer:MaxAttempts deve ser maior que zero.")
            .Validate(options => options.Interval is null || options.Interval > TimeSpan.Zero, "Analyzer:Interval deve ser maior que zero.")
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        if (runCollectionWorker)
        {
            services.AddHostedService<CollectionWorker>();
        }

        return services;
    }
}
