using NtRadar.Domain.Entities;

namespace NtRadar.Application.Interfaces;

// Versões das Notas Técnicas; Add só marca para gravar (IUnitOfWork.SaveChangesAsync grava)
public interface INoteVersionRepository
{
    Task<NoteVersion?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    // Todas as versões de uma NT (qualquer ordem)
    Task<IReadOnlyList<NoteVersion>> ListByNoteAsync(Guid technicalNoteId, CancellationToken cancellationToken = default);

    void Add(NoteVersion version);
}
