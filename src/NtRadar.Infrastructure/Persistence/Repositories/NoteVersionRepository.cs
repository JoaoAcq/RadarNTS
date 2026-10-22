using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Features.Collection;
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

    // Coletor (T-205): versões gravadas das categorias pedidas, sem rastreamento; o Contains vira "= ANY(@codes)"
    // Os códigos chegam em maiúsculas, como Category grava
    public async Task<IReadOnlyList<KnownNoteVersion>> ListKnownAsync(IReadOnlyCollection<string> categoryCodes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(categoryCodes);

        if (categoryCodes.Count == 0)
        {
            return [];
        }

        return await (
                from version in context.NoteVersions.AsNoTracking()
                join note in context.TechnicalNotes.AsNoTracking() on version.TechnicalNoteId equals note.Id
                join category in context.Categories.AsNoTracking() on note.CategoryId equals category.Id
                where categoryCodes.Contains(category.Code)
                select new KnownNoteVersion(
                    category.Code,
                    note.Number,
                    version.Version,
                    version.PdfSha256,
                    version.PdfUrl,
                    version.PublishedOn,
                    note.Id,
                    version.Id))
            .ToListAsync(cancellationToken);
    }

    public void Add(NoteVersion version)
    {
        context.NoteVersions.Add(version);
    }
}
