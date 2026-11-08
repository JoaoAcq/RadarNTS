using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NtRadar.Application.Features.Collection;
using NtRadar.Worker.Collection;
using NtRadar.Worker.Tests.Fakes;

namespace NtRadar.Worker.Tests.Collection;

// CollectionWorker (T-205): liga/desliga por configuração, executa a coleta a cada intervalo com um escopo
// por execução e nunca derruba o host. O relógio é o FakeTimeProvider: nada espera horas de verdade
public sealed class CollectionWorkerTests : IAsyncDisposable
{
    private static readonly TimeSpan Step = TimeSpan.FromMinutes(5);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 10, 21, 0, 0, 0, TimeSpan.Zero));
    private readonly CollectionRunLog _log = new();
    private readonly CollectionStatusLog _status = new();
    private ServiceProvider? _provider;

    public async ValueTask DisposeAsync()
    {
        if (_provider is not null)
        {
            await _provider.DisposeAsync();
        }
    }

    // Intervalo de 1 h, atraso inicial de 5 min e varredura completa a cada 4 h (valores pequenos para o teste)
    private static Dictionary<string, string?> EnabledSettings(params (string Key, string? Value)[] overrides)
    {
        Dictionary<string, string?> settings = new()
        {
            ["Collector:Enabled"] = "true",
            ["Collector:Interval"] = "01:00:00",
            ["Collector:InitialDelay"] = "00:05:00",
            ["Collector:FullSweepInterval"] = "04:00:00",
        };

        foreach ((string key, string? value) in overrides)
        {
            settings[key] = value;
        }

        return settings;
    }

    private CollectionWorker CreateWorker(Dictionary<string, string?> settings)
    {
        ServiceCollection services = new();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<TimeProvider>(_time);
        services.AddSingleton(_log);
        services.AddScoped<ICollectionService, FakeCollectionService>();
        services.AddSingleton(_status);
        services.AddScoped<ICollectionStatusService, FakeCollectionStatusService>();
        services.AddWorker();

        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        return Assert.IsType<CollectionWorker>(Assert.Single(_provider.GetServices<IHostedService>()));
    }

    // Avança o relógio falso em passos até a execução esperada acontecer (o worker roda em outra thread)
    private async Task AdvanceUntilRunAsync(int expectedRuns, TimeSpan maxAdvance)
    {
        TimeSpan advanced = TimeSpan.Zero;
        while (_log.Count < expectedRuns)
        {
            Assert.True(advanced < maxAdvance, $"A execução {expectedRuns} não aconteceu em {maxAdvance} de relógio.");
            _time.Advance(Step);
            advanced += Step;
            await _log.WaitForRunAsync(TimeSpan.FromMilliseconds(50));
        }
    }

    [Fact]
    public async Task Disabled_DoesNothing()
    {
        CollectionWorker worker = CreateWorker(new Dictionary<string, string?> { ["Collector:Enabled"] = "false" });

        await worker.StartAsync(CancellationToken.None);
        await worker.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));
        _time.Advance(TimeSpan.FromDays(1));
        await Task.Delay(100);

        Assert.Equal(0, _log.Count);
        await worker.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Enabled_RunsAfterInitialDelayThenOncePerTick()
    {
        CollectionWorker worker = CreateWorker(EnabledSettings());
        await worker.StartAsync(CancellationToken.None);

        // Nada roda antes do atraso inicial
        await Task.Delay(100);
        Assert.Equal(0, _log.Count);

        await AdvanceUntilRunAsync(1, TimeSpan.FromMinutes(30));
        await AdvanceUntilRunAsync(2, TimeSpan.FromHours(2));

        // Entre dois ticks nada roda
        _time.Advance(TimeSpan.FromMinutes(50));
        await Task.Delay(100);
        Assert.Equal(2, _log.Count);

        await AdvanceUntilRunAsync(3, TimeSpan.FromHours(1));

        // Um escopo (instância do serviço scoped) por execução
        Assert.Equal(3, _log.Instances.Distinct().Count());

        await worker.StopAsync(CancellationToken.None);
        Assert.True(worker.ExecuteTask!.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task Enabled_PassesTimeoutsFromOptions()
    {
        CollectionWorker worker = CreateWorker(EnabledSettings(("Collector:SourceTimeout", "00:00:30"), ("Collector:PdfTimeout", "00:01:30")));
        await worker.StartAsync(CancellationToken.None);

        await AdvanceUntilRunAsync(1, TimeSpan.FromMinutes(30));

        CollectionRunOptions options = Assert.Single(_log.Options);
        Assert.Equal(TimeSpan.FromSeconds(30), options.SourceTimeout);
        Assert.Equal(TimeSpan.FromSeconds(90), options.PdfTimeout);
        await worker.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task FailingRun_DoesNotStopTheLoop()
    {
        _log.FailingRuns.Add(1);
        CollectionWorker worker = CreateWorker(EnabledSettings());
        await worker.StartAsync(CancellationToken.None);

        await AdvanceUntilRunAsync(1, TimeSpan.FromMinutes(30));
        await AdvanceUntilRunAsync(2, TimeSpan.FromHours(2));

        Assert.False(worker.ExecuteTask!.IsCompleted);
        await worker.StopAsync(CancellationToken.None);
        Assert.True(worker.ExecuteTask.IsCompletedSuccessfully);
    }

    // T-407: cada execução é gravada para a barra superior, com o resultado (a que lançou exceção como Failed)
    [Fact]
    public async Task EachRun_IsRecordedWithItsOutcome()
    {
        _log.FailingRuns.Add(2);
        CollectionWorker worker = CreateWorker(EnabledSettings());
        await worker.StartAsync(CancellationToken.None);

        await AdvanceUntilRunAsync(1, TimeSpan.FromMinutes(30));
        await AdvanceUntilRunAsync(2, TimeSpan.FromHours(2));
        await AdvanceUntilRunAsync(3, TimeSpan.FromHours(2));
        await WaitForRecordsAsync(3);

        Assert.Equal(
            [CollectionRunOutcome.Succeeded, CollectionRunOutcome.Failed, CollectionRunOutcome.Succeeded],
            _status.Runs.Select(run => run.Outcome));
        Assert.Equal([true, false, false], _status.Runs.Select(run => run.FullSweep));
        Assert.All(_status.Runs, run => Assert.True(run.StartedAt <= run.FinishedAt));
        Assert.Equal(1, _status.Runs[0].NewNotes);
        await worker.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task RecordingFailure_DoesNotStopTheLoop()
    {
        _status.FailRecording = true;
        CollectionWorker worker = CreateWorker(EnabledSettings());
        await worker.StartAsync(CancellationToken.None);

        await AdvanceUntilRunAsync(1, TimeSpan.FromMinutes(30));
        await AdvanceUntilRunAsync(2, TimeSpan.FromHours(2));
        await WaitForRecordsAsync(2);

        Assert.Equal(2, _status.Attempts);
        Assert.False(worker.ExecuteTask!.IsCompleted);
        await worker.StopAsync(CancellationToken.None);
        Assert.True(worker.ExecuteTask.IsCompletedSuccessfully);
    }

    // A gravação acontece logo depois da coleta, na thread do worker
    private async Task WaitForRecordsAsync(int expected)
    {
        for (int i = 0; i < 100 && _status.Attempts < expected; i++)
        {
            await _status.WaitForRecordAsync(TimeSpan.FromMilliseconds(50));
        }

        Assert.Equal(expected, _status.Attempts);
    }

    [Fact]
    public async Task FullSweep_RunsOnFirstExecutionAndThenOncePerFullSweepInterval()
    {
        CollectionWorker worker = CreateWorker(EnabledSettings());
        await worker.StartAsync(CancellationToken.None);

        await AdvanceUntilRunAsync(1, TimeSpan.FromMinutes(30));
        for (int run = 2; run <= 6; run++)
        {
            await AdvanceUntilRunAsync(run, TimeSpan.FromHours(2));
        }

        // 1ª execução (sem varredura anterior) e a do tick de 4 h depois; as demais só baixam o que mudou
        Assert.Equal([true, false, false, false, true, false], _log.Options.Select(options => options.FullSweep));
        await worker.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task FullSweep_FailedRunDoesNotCountAsSweep()
    {
        _log.FailingRuns.Add(1);
        CollectionWorker worker = CreateWorker(EnabledSettings());
        await worker.StartAsync(CancellationToken.None);

        await AdvanceUntilRunAsync(1, TimeSpan.FromMinutes(30));
        await AdvanceUntilRunAsync(2, TimeSpan.FromHours(2));

        Assert.Equal([true, true], _log.Options.Select(options => options.FullSweep));
        await worker.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task DeferredRevision_ForcesFullSweepOnNextRun()
    {
        // Revisão adiada (análise em andamento) na 2ª execução: a 3ª refaz a varredura completa, sem esperar a diária
        _log.DeferringRuns.Add(2);
        CollectionWorker worker = CreateWorker(EnabledSettings());
        await worker.StartAsync(CancellationToken.None);

        await AdvanceUntilRunAsync(1, TimeSpan.FromMinutes(30));
        for (int run = 2; run <= 4; run++)
        {
            await AdvanceUntilRunAsync(run, TimeSpan.FromHours(2));
        }

        Assert.Equal([true, false, true, false], _log.Options.Select(options => options.FullSweep));
        await worker.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Stop_DuringInitialDelay_CompletesGracefully()
    {
        CollectionWorker worker = CreateWorker(EnabledSettings());
        await worker.StartAsync(CancellationToken.None);

        await worker.StopAsync(CancellationToken.None);

        // Parado antes de começar o ExecuteTask pode terminar como cancelado (BackgroundService do .NET 10), nunca com falha
        Assert.True(worker.ExecuteTask!.IsCompleted);
        Assert.False(worker.ExecuteTask.IsFaulted);
        Assert.Equal(0, _log.Count);
    }

    [Fact]
    public void Options_Defaults_FollowD07()
    {
        CreateWorker([]);

        CollectorOptions options = _provider!.GetRequiredService<IOptions<CollectorOptions>>().Value;

        Assert.Equal(TimeSpan.FromHours(6), options.Interval);
        Assert.Equal(TimeSpan.FromHours(24), options.FullSweepInterval);
        Assert.Equal(TimeSpan.FromMinutes(2), options.InitialDelay);
        Assert.Equal(CollectionRunOptions.DefaultSourceTimeout, options.SourceTimeout);
        Assert.Equal(CollectionRunOptions.DefaultPdfTimeout, options.PdfTimeout);
    }

    [Theory]
    [InlineData(null, null, false)]
    [InlineData(null, "Host=localhost", true)]
    [InlineData("false", "Host=localhost", false)]
    [InlineData("true", null, true)]
    public void Options_Enabled_DefaultsToWhetherADatabaseIsConfigured(string? enabled, string? connectionString, bool expected)
    {
        // Sem ConnectionStrings:Default (smoke tests da Web, dev sem banco) a coleta fica desligada, salvo pedido explícito
        CreateWorker(new Dictionary<string, string?> { ["Collector:Enabled"] = enabled, ["ConnectionStrings:Default"] = connectionString });

        CollectorOptions options = _provider!.GetRequiredService<IOptions<CollectorOptions>>().Value;

        Assert.Equal(expected, options.Enabled);
    }

    [Theory]
    [InlineData("Collector:Interval", "00:00:00")]
    [InlineData("Collector:FullSweepInterval", "-01:00:00")]
    [InlineData("Collector:InitialDelay", "-00:01:00")]
    [InlineData("Collector:InitialDelay", "06:00:00")]
    [InlineData("Collector:SourceTimeout", "00:00:00")]
    [InlineData("Collector:PdfTimeout", "00:00:00")]
    public void Options_InvalidValues_AreRejected(string key, string value)
    {
        CreateWorker(new Dictionary<string, string?> { [key] = value });

        Assert.Throws<OptionsValidationException>(() => _provider!.GetRequiredService<IOptions<CollectorOptions>>().Value);
    }
}
