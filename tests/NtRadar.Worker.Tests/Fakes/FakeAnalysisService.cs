using NtRadar.Application.Features.Analysis;

namespace NtRadar.Worker.Tests.Fakes;

// Registro compartilhado entre as instâncias (uma por escopo) do serviço de análise falso
internal sealed class AnalysisRunLog
{
    private readonly SemaphoreSlim _runs = new(0);

    public List<AnalysisRunOptions> Options { get; } = [];

    // Resumo devolvido por execução (pela ordem: 1 = primeira); sem configuração, um resumo vazio
    public Dictionary<int, AnalysisRunSummary> Summaries { get; } = [];

    // Execuções que devem lançar exceção
    public HashSet<int> FailingRuns { get; } = [];

    public int Count
    {
        get
        {
            lock (Options)
            {
                return Options.Count;
            }
        }
    }

    public int Record(AnalysisRunOptions options)
    {
        int count;
        lock (Options)
        {
            Options.Add(options);
            count = Options.Count;
        }

        _runs.Release();
        return count;
    }

    public Task<bool> WaitForRunAsync(TimeSpan timeout) => _runs.WaitAsync(timeout);
}

internal sealed class FakeAnalysisService(AnalysisRunLog log) : IAnalysisService
{
    public static AnalysisRunSummary Empty { get; } = new(0, 0, 0, 0, 0, 0, AnalysisRunStopReason.None, null);

    public Task<AnalysisRunSummary> AnalyzePendingAsync(AnalysisRunOptions options, CancellationToken cancellationToken = default)
    {
        int run = log.Record(options);

        if (log.FailingRuns.Contains(run))
        {
            throw new InvalidOperationException("banco fora do ar");
        }

        return Task.FromResult(log.Summaries.TryGetValue(run, out AnalysisRunSummary? summary) ? summary : Empty);
    }
}
