using NtRadar.Application.Features.Collection;

namespace NtRadar.Worker.Tests.Fakes;

// Registro compartilhado entre as instâncias (uma por escopo) do serviço de coleta falso
internal sealed class CollectionRunLog
{
    private readonly SemaphoreSlim _runs = new(0);

    public List<CollectionRunOptions> Options { get; } = [];

    public List<Guid> Instances { get; } = [];

    // Execuções que devem lançar exceção (pela ordem: 1 = primeira execução)
    public HashSet<int> FailingRuns { get; } = [];

    // Execuções que devolvem uma revisão adiada (análise em andamento)
    public HashSet<int> DeferringRuns { get; } = [];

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

    public void Record(CollectionRunOptions options, Guid instance)
    {
        lock (Options)
        {
            Options.Add(options);
            Instances.Add(instance);
        }

        _runs.Release();
    }

    // Espera (em tempo real) a próxima execução ser registrada
    public Task<bool> WaitForRunAsync(TimeSpan timeout) => _runs.WaitAsync(timeout);
}

// Serviço de coleta falso: registrado como scoped, registra cada execução e o escopo (instância) que a fez
internal sealed class FakeCollectionService(CollectionRunLog log) : ICollectionService
{
    private readonly Guid _instance = Guid.NewGuid();

    public Task<CollectionSummary> RunAsync(CollectionRunOptions options, CancellationToken cancellationToken = default)
    {
        log.Record(options, _instance);

        if (log.FailingRuns.Contains(log.Count))
        {
            throw new InvalidOperationException("banco fora do ar");
        }

        int deferred = log.DeferringRuns.Contains(log.Count) ? 1 : 0;
        SourceCollectionResult result = new("nfe", 1, 1, 0, 0, 0, 0, 0, deferred, 0, null);
        return Task.FromResult(new CollectionSummary([result]));
    }
}
