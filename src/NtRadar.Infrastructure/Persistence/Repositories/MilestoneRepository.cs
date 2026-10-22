using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;

namespace NtRadar.Infrastructure.Persistence.Repositories;

public sealed class MilestoneRepository(NtRadarDbContext context) : IMilestoneRepository
{
    // Rastreado: a correção manual (Milestone.Correct) é gravada pelo SaveChanges da unidade de trabalho
    public Task<Milestone?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return context.Milestones.SingleOrDefaultAsync(milestone => milestone.Id == id, cancellationToken);
    }

    // Só leitura (Cronograma): sem rastreamento; o Contains vira "= ANY(@ids)" no PostgreSQL
    public async Task<IReadOnlyList<Milestone>> ListByVersionsAsync(IReadOnlyCollection<Guid> noteVersionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(noteVersionIds);

        if (noteVersionIds.Count == 0)
        {
            return [];
        }

        return await context.Milestones
            .AsNoTracking()
            .Where(milestone => noteVersionIds.Contains(milestone.NoteVersionId))
            .ToListAsync(cancellationToken);
    }

    public void Add(Milestone milestone)
    {
        context.Milestones.Add(milestone);
    }

    // Remove anexa o marco como Deleted mesmo que tenha vindo sem rastreamento (ListByVersionsAsync)
    public void Remove(Milestone milestone)
    {
        context.Milestones.Remove(milestone);
    }
}
