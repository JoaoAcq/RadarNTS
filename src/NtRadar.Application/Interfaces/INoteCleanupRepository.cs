using NtRadar.Domain.Entities;

namespace NtRadar.Application.Interfaces;

// Manutenção (T-206): leitura e remoção das NTs que deixaram de ser vigentes no portal.
// Os métodos de carga devolvem entidades rastreadas; os Remove só marcam e IUnitOfWork.SaveChangesAsync grava.
// Marcos têm token de concorrência (xmin): a remoção é feita sempre sobre o que foi carregado por este repositório
public interface INoteCleanupRepository
{
    // Retrato (só leitura) das NTs gravadas da categoria; categoryCode em maiúsculas, como Category grava
    Task<IReadOnlyList<StoredNote>> ListNotesAsync(string categoryCode, CancellationToken cancellationToken = default);

    // Carrega rastreado tudo o que depende da NT (anotações, acompanhamentos, marcos, análises, versões) e a própria NT;
    // null quando a NT já não existe
    Task<NoteDeletion?> LoadForDeletionAsync(Guid technicalNoteId, CancellationToken cancellationToken = default);

    void Remove(Annotation annotation);

    void Remove(Tracking tracking);

    void Remove(Milestone milestone);

    void Remove(Analysis analysis);

    void Remove(NoteVersion version);

    void Remove(TechnicalNote note);
}

// Identificação de uma NT gravada (só leitura)
// TrackingCount/AnnotationCount: dados de usuários que se perderiam com a remoção da NT
public sealed record StoredNote(Guid Id, string Number, string Title, int TrackingCount = 0, int AnnotationCount = 0);

// Tudo o que precisa sair do banco junto com a NT, já rastreado
public sealed record NoteDeletion(
    TechnicalNote Note,
    IReadOnlyList<NoteVersion> Versions,
    IReadOnlyList<Analysis> Analyses,
    IReadOnlyList<Milestone> Milestones,
    IReadOnlyList<Tracking> Trackings,
    IReadOnlyList<Annotation> Annotations);
