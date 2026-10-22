using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NtRadar.Application.Features.Collection;

namespace NtRadar.Worker.Collection;

// Executa a coleta (ICollectionService) periodicamente (T-205, D-07): primeira execução depois de InitialDelay e
// depois a cada Interval (PeriodicTimer sobre o TimeProvider, para ser testável). Cada execução usa um escopo de DI
// próprio (DbContext novo). Nenhuma exceção derruba o host: a falha é registrada no log e o próximo tick tenta de novo.
// A varredura completa é decidida pelo relógio (FullSweepPolicy) e só conta como feita quando a execução termina;
// ela também é forçada na execução seguinte a uma que adiou revisões (análise em andamento), para refazê-las logo.
public sealed class CollectionWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<CollectorOptions> options,
    TimeProvider timeProvider,
    ILogger<CollectionWorker> logger) : BackgroundService
{
    // Só o laço do worker acessa (uma execução por vez)
    private DateTimeOffset? _lastFullSweep;

    // Ligado quando a última execução adiou revisões: a próxima faz a varredura completa
    private bool _retryDeferredRevisions;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        CollectorOptions settings = options.Value;
        if (settings.Enabled != true)
        {
            logger.LogInformation("Coleta desligada (Collector:Enabled = false ou sem ConnectionStrings:Default).");
            return;
        }

        logger.LogInformation(
            "Coleta ligada: primeira execução em {InitialDelay}, depois a cada {Interval}; varredura completa a cada {FullSweepInterval}.",
            settings.InitialDelay,
            settings.Interval,
            settings.FullSweepInterval);

        try
        {
            // O timer começa a contar junto com o host: os ticks não escorregam com a duração das execuções
            using PeriodicTimer timer = new(settings.Interval, timeProvider);

            if (settings.InitialDelay > TimeSpan.Zero)
            {
                await Task.Delay(settings.InitialDelay, timeProvider, stoppingToken);
            }

            await RunOnceAsync(settings, stoppingToken);

            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await RunOnceAsync(settings, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host parando: encerra sem erro
        }
    }

    private async Task RunOnceAsync(CollectorOptions settings, CancellationToken stoppingToken)
    {
        DateTimeOffset startedAt = timeProvider.GetUtcNow();
        bool fullSweep = _retryDeferredRevisions
            || FullSweepPolicy.IsDue(_lastFullSweep, startedAt, settings.FullSweepInterval, settings.Interval);
        CollectionRunOptions runOptions = new(fullSweep)
        {
            SourceTimeout = settings.SourceTimeout,
            PdfTimeout = settings.PdfTimeout,
        };

        try
        {
            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
            ICollectionService collection = scope.ServiceProvider.GetRequiredService<ICollectionService>();

            CollectionSummary summary = await collection.RunAsync(runOptions, stoppingToken);

            if (fullSweep)
            {
                _lastFullSweep = startedAt;
            }

            _retryDeferredRevisions = summary.DeferredRevisions > 0;

            LogSummary(summary, fullSweep, timeProvider.GetUtcNow() - startedAt);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Execução da coleta falhou; nova tentativa no próximo intervalo.");
        }
    }

    private void LogSummary(CollectionSummary summary, bool fullSweep, TimeSpan elapsed)
    {
        logger.LogInformation(
            "Coleta concluída em {Elapsed} (varredura completa: {FullSweep}) com {SourceCount} fontes.",
            elapsed,
            fullSweep,
            summary.Sources.Count);

        foreach (SourceCollectionResult source in summary.Sources)
        {
            if (source.Succeeded)
            {
                logger.LogInformation(
                    "Fonte {SourceName}: {Collected} coletadas, {NewNotes} NTs novas, {NewVersions} versões novas, {Revised} revisadas, " +
                    "{HashRecorded} com hash gravado, {Unchanged} sem mudança, {Skipped} ignoradas, {Deferred} revisões adiadas, {Failures} falhas.",
                    source.SourceName,
                    source.Collected,
                    source.NewNotes,
                    source.NewVersions,
                    source.Revised,
                    source.HashRecorded,
                    source.Unchanged,
                    source.Skipped,
                    source.Deferred,
                    source.Failures);
            }
            else
            {
                logger.LogWarning("Fonte {SourceName} falhou: {Error}", source.SourceName, source.Error);
            }
        }
    }
}
