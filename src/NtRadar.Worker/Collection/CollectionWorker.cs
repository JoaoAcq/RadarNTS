using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NtRadar.Application.Features.Analysis;
using NtRadar.Application.Features.Collection;
using NtRadar.Worker.Analysis;

namespace NtRadar.Worker.Collection;

// Executa a coleta (ICollectionService) periodicamente (T-205, D-07): primeira execução depois de InitialDelay e
// depois a cada Interval (PeriodicTimer sobre o TimeProvider, para ser testável). Cada execução usa um escopo de DI
// próprio (DbContext novo). Nenhuma exceção derruba o host: a falha é registrada no log e o próximo tick tenta de novo.
// A varredura completa é decidida pelo relógio (FullSweepPolicy) e só conta como feita quando a execução termina;
// ela também é forçada na execução seguinte a uma que adiou revisões (análise em andamento), para refazê-las logo.
// Análise por IA (T-303): com Analyzer:Enabled, cada execução analisa as versões pendentes logo depois da coleta, num
// escopo próprio (escolha mais simples que um segundo laço: as versões novas são analisadas assim que coletadas e há
// um único lugar para ligar/desligar nos testes). A falha da coleta não impede a análise, e vice-versa. Depois de um
// limite do provedor (RateLimited) a análise fica parada até passar o RetryAfter informado.
// T-304: com a análise desligada ou parada pelo limite do provedor, cada execução ainda recupera as análises presas em
// InProgress (IAnalysisService.RecoverStuckAsync, sem chamar a IA); senão uma versão presa faria toda coleta adiar a
// revisão dela e virar varredura completa.
// T-407: cada execução (com resumo ou com exceção) é gravada pelo ICollectionStatusService, para a barra superior.
// Analyzer:Interval (opcional): um segundo laço roda só a análise nesse intervalo, entre as coletas. Coleta e análise
// nunca rodam ao mesmo tempo (o _gate serializa as duas), então o estado abaixo continua acessado por um laço por vez.
public sealed class CollectionWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<CollectorOptions> options,
    IOptions<AnalyzerOptions> analyzerOptions,
    TimeProvider timeProvider,
    ILogger<CollectionWorker> logger) : BackgroundService
{
    // Uma execução por vez (coleta + análise, ou só a análise do laço de Analyzer:Interval)
    private readonly SemaphoreSlim _gate = new(1, 1);

    // Só acessado com o _gate
    private DateTimeOffset? _lastFullSweep;

    // Antes deste instante a análise não roda (limite do provedor com Retry-After)
    private DateTimeOffset? _analysisNotBefore;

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

        AnalyzerOptions analyzer = analyzerOptions.Value;
        if (analyzer.Enabled == true)
        {
            logger.LogInformation(
                "Análise por IA ligada: até {MaxVersions} versões depois de cada coleta; análise presa volta a Pending depois de {StuckAfter}.",
                analyzer.MaxVersionsPerRun,
                analyzer.StuckAfter);
        }
        else
        {
            logger.LogInformation("Análise por IA desligada (Analyzer:Enabled = false ou sem NoteAnalyzer:ApiKey).");
        }

        Task analysisLoop = Task.CompletedTask;
        if (analyzer is { Enabled: true, Interval: { } analysisInterval })
        {
            logger.LogInformation("Análise por IA também a cada {AnalysisInterval}, entre as coletas.", analysisInterval);
            analysisLoop = AnalysisLoopAsync(settings, analysisInterval, stoppingToken);
        }

        await Task.WhenAll(CollectionLoopAsync(settings, stoppingToken), analysisLoop);
    }

    private async Task CollectionLoopAsync(CollectorOptions settings, CancellationToken stoppingToken)
    {
        try
        {
            // O timer começa a contar junto com o host: os ticks não escorregam com a duração das execuções
            using PeriodicTimer timer = new(settings.Interval, timeProvider);

            if (settings.InitialDelay > TimeSpan.Zero)
            {
                await Task.Delay(settings.InitialDelay, timeProvider, stoppingToken);
            }

            await RunExclusiveAsync(() => RunOnceAsync(settings, stoppingToken), stoppingToken);

            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await RunExclusiveAsync(() => RunOnceAsync(settings, stoppingToken), stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host parando: encerra sem erro
        }
    }

    // Laço só da análise (Analyzer:Interval): o primeiro tick vem um intervalo depois do InitialDelay, quando a primeira
    // coleta já analisou o que tinha; a análise depois de cada coleta continua igual
    private async Task AnalysisLoopAsync(CollectorOptions settings, TimeSpan interval, CancellationToken stoppingToken)
    {
        try
        {
            if (settings.InitialDelay > TimeSpan.Zero)
            {
                await Task.Delay(settings.InitialDelay, timeProvider, stoppingToken);
            }

            using PeriodicTimer timer = new(interval, timeProvider);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await RunExclusiveAsync(() => RunAnalysisAsync(settings, analyzerOptions.Value, stoppingToken), stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host parando: encerra sem erro
        }
    }

    private async Task RunExclusiveAsync(Func<Task> run, CancellationToken stoppingToken)
    {
        await _gate.WaitAsync(stoppingToken);
        try
        {
            await run();
        }
        finally
        {
            _gate.Release();
        }
    }

    public override void Dispose()
    {
        _gate.Dispose();
        base.Dispose();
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

        CollectionRunRecord run;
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
            run = CollectionRunRecord.FromSummary(startedAt, timeProvider.GetUtcNow(), fullSweep, summary);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Execução da coleta falhou; nova tentativa no próximo intervalo.");
            run = CollectionRunRecord.FromFailure(startedAt, timeProvider.GetUtcNow(), fullSweep);
        }

        await RecordRunAsync(run, stoppingToken);
        await RunAnalysisAsync(settings, analyzerOptions.Value, stoppingToken);
    }

    // T-407: grava a execução para a barra superior (CollectionStatus), num escopo próprio (o DbContext da coleta pode ter
    // ficado com entidades recusadas). Falha ao gravar só vai para o log: não impede a análise nem a próxima coleta
    private async Task RecordRunAsync(CollectionRunRecord run, CancellationToken stoppingToken)
    {
        try
        {
            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
            ICollectionStatusService status = scope.ServiceProvider.GetRequiredService<ICollectionStatusService>();

            await status.RecordRunAsync(run, stoppingToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Não foi possível gravar a situação da coleta ({Outcome}).", run.Outcome);
        }
    }

    private async Task RunAnalysisAsync(CollectorOptions collector, AnalyzerOptions analyzer, CancellationToken stoppingToken)
    {
        AnalysisRunOptions runOptions = new(analyzer.MaxVersionsPerRun, analyzer.StuckAfter)
        {
            PdfTimeout = collector.PdfTimeout,
            MaxAttempts = analyzer.MaxAttempts,
        };

        if (analyzer.Enabled != true)
        {
            await RecoverStuckAnalysesAsync(runOptions, stoppingToken);
            return;
        }

        DateTimeOffset startedAt = timeProvider.GetUtcNow();
        if (_analysisNotBefore is { } notBefore && startedAt < notBefore)
        {
            logger.LogInformation("Análise por IA adiada até {NotBefore} (limite do provedor).", notBefore);
            await RecoverStuckAnalysesAsync(runOptions, stoppingToken);
            return;
        }

        try
        {
            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
            IAnalysisService analysis = scope.ServiceProvider.GetRequiredService<IAnalysisService>();

            AnalysisRunSummary summary = await analysis.AnalyzePendingAsync(runOptions, stoppingToken);

            _analysisNotBefore = summary is { StopReason: AnalysisRunStopReason.RateLimited, RetryAfter: { } retryAfter }
                ? timeProvider.GetUtcNow() + retryAfter
                : null;

            logger.LogInformation(
                "Análise por IA concluída em {Elapsed}: {Completed} concluídas, {Failed} com falha, {Retried} adiadas, {Recovered} recuperadas, " +
                "{MilestonesCreated} marcos gravados, {MilestonesUnverified} não verificados (guardados para revisão); parada: {StopReason}.",
                timeProvider.GetUtcNow() - startedAt,
                summary.Completed,
                summary.Failed,
                summary.Retried,
                summary.Recovered,
                summary.MilestonesCreated,
                summary.MilestonesUnverified,
                summary.StopReason);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Execução da análise por IA falhou; nova tentativa depois da próxima coleta.");
        }
    }

    // Só a recuperação de análises presas (sem IA); a falha é registrada e a próxima execução tenta de novo
    private async Task RecoverStuckAnalysesAsync(AnalysisRunOptions runOptions, CancellationToken stoppingToken)
    {
        try
        {
            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
            IAnalysisService analysis = scope.ServiceProvider.GetRequiredService<IAnalysisService>();

            AnalysisRunSummary summary = await analysis.RecoverStuckAsync(runOptions, stoppingToken);
            if (summary.Recovered > 0 || summary.Failed > 0)
            {
                logger.LogInformation(
                    "Análises presas tratadas sem a análise por IA: {Recovered} voltaram a Pending, {Failed} esgotaram as tentativas.",
                    summary.Recovered,
                    summary.Failed);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Recuperação das análises presas falhou; nova tentativa depois da próxima coleta.");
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
