using NtRadar.Application.Features.Collection;
using NtRadar.Application.Interfaces;

namespace NtRadar.Application.Tests.Fakes;

// Fake do repositório de execuções: Add fica pendente até o SaveChangesAsync, como no EF
internal sealed class FakeCollectionRunRepository : ICollectionRunRepository, IUnitOfWork
{
    private readonly List<CollectionRunRecord> _pending = [];
    private readonly List<CollectionRunRecord> _saved = [];

    public int SaveCount { get; private set; }

    public void Add(CollectionRunRecord run) => _pending.Add(run);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        _saved.AddRange(_pending);
        _pending.Clear();
        SaveCount++;
        return Task.CompletedTask;
    }

    public Task<CollectionRunRecord?> GetLatestAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_saved.OrderByDescending(run => run.FinishedAt).FirstOrDefault());
    }

    public Task<DateTimeOffset?> GetLastSucceededAtAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_saved
            .Where(run => run.Outcome == CollectionRunOutcome.Succeeded)
            .Select(run => (DateTimeOffset?)run.FinishedAt)
            .Max());
    }
}
