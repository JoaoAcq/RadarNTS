using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Features.Collection;
using NtRadar.Application.Interfaces;
using NtRadar.Infrastructure.Persistence.Entities;

namespace NtRadar.Infrastructure.Persistence.Repositories;

// Execuções da coleta (T-407): o Worker grava uma linha por execução; a barra superior lê a última (índice em finished_at)
public sealed class CollectionRunRepository(NtRadarDbContext context) : ICollectionRunRepository
{
    public void Add(CollectionRunRecord run)
    {
        context.CollectionRuns.Add(CollectionRunEntity.From(run));
    }

    public async Task<CollectionRunRecord?> GetLatestAsync(CancellationToken cancellationToken = default)
    {
        CollectionRunEntity? latest = await context.CollectionRuns
            .AsNoTracking()
            .OrderByDescending(run => run.FinishedAt)
            .FirstOrDefaultAsync(cancellationToken);

        return latest?.ToRecord();
    }

    public Task<DateTimeOffset?> GetLastSucceededAtAsync(CancellationToken cancellationToken = default)
    {
        return context.CollectionRuns
            .AsNoTracking()
            .Where(run => run.Outcome == CollectionRunOutcome.Succeeded)
            .OrderByDescending(run => run.FinishedAt)
            .Select(run => (DateTimeOffset?)run.FinishedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
