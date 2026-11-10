using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NtRadar.Application.Features.Analysis;
using NtRadar.Application.Features.Collection;
using NtRadar.Worker.Analysis;
using NtRadar.Worker.Collection;
using NtRadar.Worker.Tests.Fakes;

namespace NtRadar.Worker.Tests.Analysis;

// Análise por IA (T-303) executada pelo CollectionWorker logo depois de cada coleta, ligada por Analyzer:Enabled
// (padrão: só com NoteAnalyzer:ApiKey configurada), respeitando o RetryAfter do limite do provedor
public sealed class AnalysisAfterCollectionTests : IAsyncDisposable
{
    private static readonly TimeSpan Step = TimeSpan.FromMinutes(5);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 10, 21, 0, 0, 0, TimeSpan.Zero));
    private readonly CollectionRunLog _collections = new();
    private readonly AnalysisRunLog _analyses = new();
    private ServiceProvider? _provider;

    public async ValueTask DisposeAsync()
    {
        if (_provider is not null)
        {
            await _provider.DisposeAsync();
        }
    }

    private static Dictionary<string, string?> Settings(params (string Key, string? Value)[] overrides)
    {
        Dictionary<string, string?> settings = new()
        {
            ["Collector:Enabled"] = "true",
            ["Collector:Interval"] = "01:00:00",
            ["Collector:InitialDelay"] = "00:05:00",
            ["Collector:FullSweepInterval"] = "04:00:00",
            ["Analyzer:Enabled"] = "true",
        };

        foreach ((string key, string? value) in overrides)
        {
            settings[key] = value;
        }

        return settings;
    }

    private ServiceProvider BuildProvider(Dictionary<string, string?> settings)
    {
        ServiceCollection services = new();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<TimeProvider>(_time);
        services.AddSingleton(_collections);
        services.AddSingleton(_analyses);
        services.AddScoped<ICollectionService, FakeCollectionService>();
        services.AddScoped<IAnalysisService, FakeAnalysisService>();
        services.AddSingleton(new CollectionStatusLog());
        services.AddScoped<ICollectionStatusService, FakeCollectionStatusService>();
        services.AddWorker();

        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        return _provider;
    }

    private CollectionWorker CreateWorker(Dictionary<string, string?> settings)
    {
        return Assert.IsType<CollectionWorker>(Assert.Single(BuildProvider(settings).GetServices<IHostedService>()));
    }

    private async Task AdvanceUntilCollectionAsync(int expectedRuns, TimeSpan maxAdvance)
    {
        TimeSpan advanced = TimeSpan.Zero;
        while (_collections.Count < expectedRuns)
        {
            Assert.True(advanced < maxAdvance, $"A coleta {expectedRuns} não aconteceu em {maxAdvance} de relógio.");
            _time.Advance(Step);
            advanced += Step;
            await _collections.WaitForRunAsync(TimeSpan.FromMilliseconds(50));
        }
    }

    // A análise roda logo depois da coleta, na mesma execução (sem avançar o relógio)
    private async Task WaitForAnalysesAsync(int expectedRuns)
    {
        for (int attempt = 0; attempt < 100 && _analyses.Count < expectedRuns; attempt++)
        {
            await _analyses.WaitForRunAsync(TimeSpan.FromMilliseconds(50));
        }

        Assert.Equal(expectedRuns, _analyses.Count);
    }

    [Fact]
    public async Task Enabled_RunsTheAnalysisAfterEachCollectionWithOptionsFromConfiguration()
    {
        CollectionWorker worker = CreateWorker(Settings(
            ("Analyzer:MaxVersionsPerRun", "3"),
            ("Analyzer:StuckAfter", "00:45:00"),
            ("Analyzer:MaxAttempts", "4"),
            ("Collector:PdfTimeout", "00:01:30")));
        await worker.StartAsync(CancellationToken.None);

        await AdvanceUntilCollectionAsync(1, TimeSpan.FromMinutes(30));
        await WaitForAnalysesAsync(1);
        await AdvanceUntilCollectionAsync(2, TimeSpan.FromHours(2));
        await WaitForAnalysesAsync(2);

        AnalysisRunOptions options = _analyses.Options[0];
        Assert.Equal(3, options.MaxVersions);
        Assert.Equal(TimeSpan.FromMinutes(45), options.StuckAfter);
        Assert.Equal(TimeSpan.FromSeconds(90), options.PdfTimeout);
        Assert.Equal(4, options.MaxAttempts);
        await worker.StopAsync(CancellationToken.None);
    }

    // Sem Task.Delay: a análise de uma execução termina (ou é pulada) antes da coleta seguinte começar, então quando a
    // coleta N+1 é registrada a decisão da execução N já foi tomada

    [Fact]
    public async Task Disabled_CollectsWithoutAnalyzing()
    {
        CollectionWorker worker = CreateWorker(Settings(("Analyzer:Enabled", "false")));
        await worker.StartAsync(CancellationToken.None);

        await AdvanceUntilCollectionAsync(3, TimeSpan.FromHours(3));

        Assert.Equal(0, _analyses.Count);
        await worker.StopAsync(CancellationToken.None);
    }

    private async Task WaitForRecoveriesAsync(int expectedRuns)
    {
        for (int attempt = 0; attempt < 100 && _analyses.RecoveryCount < expectedRuns; attempt++)
        {
            await _analyses.WaitForRecoveryAsync(TimeSpan.FromMilliseconds(50));
        }

        Assert.Equal(expectedRuns, _analyses.RecoveryCount);
    }

    // T-304 (2ª revisão da T-303): sem a análise, uma versão presa em InProgress forçaria toda coleta a ser varredura
    // completa; a recuperação roda depois de cada coleta mesmo com a análise desligada
    [Fact]
    public async Task Disabled_StillRecoversStuckAnalysesAfterEachCollection()
    {
        CollectionWorker worker = CreateWorker(Settings(
            ("Analyzer:Enabled", "false"),
            ("Analyzer:StuckAfter", "00:45:00"),
            ("Analyzer:MaxAttempts", "4")));
        await worker.StartAsync(CancellationToken.None);

        await AdvanceUntilCollectionAsync(1, TimeSpan.FromMinutes(30));
        await WaitForRecoveriesAsync(1);
        await AdvanceUntilCollectionAsync(2, TimeSpan.FromHours(2));
        await WaitForRecoveriesAsync(2);

        Assert.Equal(0, _analyses.Count);
        AnalysisRunOptions options = _analyses.Recoveries[0];
        Assert.Equal(TimeSpan.FromMinutes(45), options.StuckAfter);
        Assert.Equal(4, options.MaxAttempts);
        await worker.StopAsync(CancellationToken.None);
    }

    // A análise completa já recupera as presas: não há chamada separada
    [Fact]
    public async Task Enabled_DoesNotRunTheSeparateRecovery()
    {
        CollectionWorker worker = CreateWorker(Settings());
        await worker.StartAsync(CancellationToken.None);

        await AdvanceUntilCollectionAsync(1, TimeSpan.FromMinutes(30));
        await WaitForAnalysesAsync(1);
        await AdvanceUntilCollectionAsync(2, TimeSpan.FromHours(2));
        await WaitForAnalysesAsync(2);

        Assert.Equal(0, _analyses.RecoveryCount);
        await worker.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task RateLimited_SkipsTheAnalysisUntilRetryAfterHasPassed()
    {
        // 1ª execução em 00:05 pede 150 min: as execuções de 01:00 e 02:00 não analisam, a de 03:00 analisa
        _analyses.Summaries[1] = FakeAnalysisService.Empty with
        {
            StopReason = AnalysisRunStopReason.RateLimited,
            RetryAfter = TimeSpan.FromMinutes(150),
        };
        CollectionWorker worker = CreateWorker(Settings());
        await worker.StartAsync(CancellationToken.None);

        await AdvanceUntilCollectionAsync(1, TimeSpan.FromMinutes(30));
        await WaitForAnalysesAsync(1);

        // Quando a 3ª coleta é registrada, as análises da 1ª e da 2ª execução já foram decididas (a 2ª, pulada);
        // a da 3ª também é pulada (02:00 < 02:35), então a contagem é exata
        await AdvanceUntilCollectionAsync(3, TimeSpan.FromHours(3));
        Assert.Equal(1, _analyses.Count);

        // Enquanto a análise está adiada, a recuperação de análises presas continua rodando (execuções de 01:00 e 02:00)
        await WaitForRecoveriesAsync(2);

        // 4ª coleta (03:00): a espera passou e a análise volta
        await AdvanceUntilCollectionAsync(4, TimeSpan.FromHours(2));
        await WaitForAnalysesAsync(2);
        await worker.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task FailingAnalysis_DoesNotStopTheLoop()
    {
        _analyses.FailingRuns.Add(1);
        CollectionWorker worker = CreateWorker(Settings());
        await worker.StartAsync(CancellationToken.None);

        await AdvanceUntilCollectionAsync(1, TimeSpan.FromMinutes(30));
        await WaitForAnalysesAsync(1);
        await AdvanceUntilCollectionAsync(2, TimeSpan.FromHours(2));
        await WaitForAnalysesAsync(2);

        Assert.False(worker.ExecuteTask!.IsCompleted);
        await worker.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task FailingCollection_StillRunsTheAnalysis()
    {
        _collections.FailingRuns.Add(1);
        CollectionWorker worker = CreateWorker(Settings());
        await worker.StartAsync(CancellationToken.None);

        await AdvanceUntilCollectionAsync(1, TimeSpan.FromMinutes(30));
        await WaitForAnalysesAsync(1);
        await worker.StopAsync(CancellationToken.None);
    }

    [Fact]
    public void Options_Defaults_RespectTheFreeTier()
    {
        AnalyzerOptions options = BuildProvider(new Dictionary<string, string?>()).GetRequiredService<IOptions<AnalyzerOptions>>().Value;

        Assert.False(options.Enabled);
        Assert.Equal(5, options.MaxVersionsPerRun);
        Assert.Equal(TimeSpan.FromMinutes(30), options.StuckAfter);
        Assert.Equal(3, options.MaxAttempts);
    }

    [Theory]
    [InlineData(null, null, false)]
    [InlineData(null, "", false)]
    [InlineData(null, "chave-de-teste", true)]
    [InlineData("false", "chave-de-teste", false)]
    [InlineData("true", null, true)]
    public void Options_Enabled_DefaultsToWhetherTheAnalyzerKeyIsConfigured(string? enabled, string? apiKey, bool expected)
    {
        Dictionary<string, string?> settings = new()
        {
            ["Analyzer:Enabled"] = enabled,
            ["NoteAnalyzer:ApiKey"] = apiKey,
        };

        AnalyzerOptions options = BuildProvider(settings).GetRequiredService<IOptions<AnalyzerOptions>>().Value;

        Assert.Equal(expected, options.Enabled);
    }

    [Theory]
    [InlineData("Analyzer:MaxVersionsPerRun", "0")]
    [InlineData("Analyzer:StuckAfter", "00:00:00")]
    [InlineData("Analyzer:MaxAttempts", "0")]
    [InlineData("Analyzer:Interval", "00:00:00")]
    public void Options_InvalidValues_AreRejected(string key, string value)
    {
        ServiceProvider provider = BuildProvider(new Dictionary<string, string?> { [key] = value });

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<AnalyzerOptions>>().Value);
    }

    // Analyzer:Interval: a análise também roda sozinha entre as coletas, para esvaziar a fila sem esperar a próxima coleta
    [Fact]
    public async Task Interval_RunsTheAnalysisBetweenCollections()
    {
        CollectionWorker worker = CreateWorker(Settings(("Analyzer:Interval", "00:15:00")));
        await worker.StartAsync(CancellationToken.None);

        await AdvanceUntilCollectionAsync(1, TimeSpan.FromMinutes(30));
        int afterFirstCollection = _analyses.Count;

        for (int step = 0; step < 6 && _analyses.Count < afterFirstCollection + 2; step++)
        {
            _time.Advance(Step);
            await _analyses.WaitForRunAsync(TimeSpan.FromMilliseconds(100));
        }

        Assert.Equal(1, _collections.Count);
        Assert.True(_analyses.Count >= afterFirstCollection + 2, $"Esperava 2 análises entre as coletas; houve {_analyses.Count - afterFirstCollection}.");
        await worker.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Interval_WithAnalysisDisabled_DoesNotRunBetweenCollections()
    {
        CollectionWorker worker = CreateWorker(Settings(("Analyzer:Enabled", "false"), ("Analyzer:Interval", "00:15:00")));
        await worker.StartAsync(CancellationToken.None);

        await AdvanceUntilCollectionAsync(1, TimeSpan.FromMinutes(30));
        for (int step = 0; step < 6; step++)
        {
            _time.Advance(Step);
            await _analyses.WaitForRunAsync(TimeSpan.FromMilliseconds(50));
        }

        Assert.Equal(0, _analyses.Count);
        await worker.StopAsync(CancellationToken.None);
    }
}
