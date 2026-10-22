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

    // Só leitura (Cronograma): sem rastreamento e, portanto, sem o xmin; o Contains vira "= ANY(@ids)" no PostgreSQL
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

    // Rastreado (T-305): o contexto guarda o xmin lido como valor original, usado no WHERE do DELETE/UPDATE
    public async Task<IReadOnlyList<Milestone>> ListByVersionsForUpdateAsync(IReadOnlyCollection<Guid> noteVersionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(noteVersionIds);

        if (noteVersionIds.Count == 0)
        {
            return [];
        }

        return await context.Milestones
            .Where(milestone => noteVersionIds.Contains(milestone.NoteVersionId))
            .ToListAsync(cancellationToken);
    }

    public void Add(Milestone milestone)
    {
        context.Milestones.Add(milestone);
    }

    // Só marco rastreado (GetByIdAsync, ListByVersionsForUpdateAsync). Um marco lido sem rastreamento não traz o xmin
    // (propriedade de sombra): o Remove o anexaria com original 0 e o DELETE ... WHERE xmin = 0 nunca casaria com a linha,
    // virando alteração concorrente falsa em toda reanálise. Recusado aqui, no ponto do erro de programação
    public void Remove(Milestone milestone)
    {
        ArgumentNullException.ThrowIfNull(milestone);

        if (context.Entry(milestone).State == EntityState.Detached)
        {
            throw new InvalidOperationException(
                $"O marco {milestone.Id} não está rastreado; carregue-o por GetByIdAsync ou ListByVersionsForUpdateAsync antes de removê-lo.");
        }

        context.Milestones.Remove(milestone);
    }
}
