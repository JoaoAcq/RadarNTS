using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;

namespace NtRadar.Infrastructure.Persistence.Repositories;

public sealed class NoteVersionRepository(NtRadarDbContext context) : INoteVersionRepository
{
    public Task<NoteVersion?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return context.NoteVersions.SingleOrDefaultAsync(version => version.Id == id, cancellationToken);
    }

    // Só leitura (checagem de versão repetida e Cronograma): sem rastreamento
    public async Task<IReadOnlyList<NoteVersion>> ListByNoteAsync(Guid technicalNoteId, CancellationToken cancellationToken = default)
    {
        return await context.NoteVersions
            .AsNoTracking()
            .Where(version => version.TechnicalNoteId == technicalNoteId)
            .ToListAsync(cancellationToken);
    }

    public void Add(NoteVersion version)
    {
        context.NoteVersions.Add(version);
    }
}
