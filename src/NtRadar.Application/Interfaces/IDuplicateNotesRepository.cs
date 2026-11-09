using NtRadar.Domain.Entities;

namespace NtRadar.Application.Interfaces;

// Manutenção (T-703): leitura e alteração para juntar versões e NTs duplicadas.
// GetSnapshotAsync é só leitura (planejamento); os Load* devolvem entidades rastreadas (marcos, análises e versões têm
// token de concorrência xmin); os Remove só marcam e IUnitOfWork.SaveChangesAsync grava
public interface IDuplicateNotesRepository
{
    // Códigos (maiúsculos) de todas as categorias gravadas
    Task<IReadOnlyList<string>> ListCategoryCodesAsync(CancellationToken cancellationToken = default);

    // Retrato (só leitura) das NTs e versões da categoria; categoryCode em maiúsculas, como Category grava
    Task<DuplicateNotesSnapshot> GetSnapshotAsync(string categoryCode, CancellationToken cancellationToken = default);

    // Carrega rastreado a versão, suas análises e seus marcos; null quando a versão já não existe
    Task<VersionMergeData?> LoadVersionAsync(Guid noteVersionId, CancellationToken cancellationToken = default);

    // Carrega rastreado a NT com acompanhamentos e anotações; null quando a NT já não existe
    Task<NoteUserData?> LoadNoteUserDataAsync(Guid technicalNoteId, CancellationToken cancellationToken = default);

    // Quantas versões a NT tem no banco além das excluídas (as que estão sendo removidas na mesma gravação)
    Task<int> CountOtherVersionsAsync(Guid technicalNoteId, IReadOnlyCollection<Guid> excludedVersionIds, CancellationToken cancellationToken = default);

    void Remove(Milestone milestone);

    void Remove(Analysis analysis);

    void Remove(NoteVersion version);

    void Remove(Tracking tracking);

    void Remove(TechnicalNote note);
}

// Retrato da categoria: NTs (com os usuários que as acompanham) e versões
public sealed record DuplicateNotesSnapshot(IReadOnlyList<SnapshotNote> Notes, IReadOnlyList<SnapshotVersion> Versions);

public sealed record SnapshotNote(Guid Id, string Number, IReadOnlyList<Guid> TrackingUserIds);

// HasCompletedAnalysis: AnalysisStatus Completed; ManualMilestoneCount: marcos com IsManuallyCorrected
public sealed record SnapshotVersion(
    Guid Id,
    Guid TechnicalNoteId,
    string? Version,
    string? PdfSha256,
    DateOnly PublishedOn,
    bool HasCompletedAnalysis,
    int MilestoneCount,
    int ManualMilestoneCount);

public sealed record VersionMergeData(NoteVersion Version, IReadOnlyList<Analysis> Analyses, IReadOnlyList<Milestone> Milestones);

public sealed record NoteUserData(TechnicalNote Note, IReadOnlyList<Tracking> Trackings, IReadOnlyList<Annotation> Annotations);
