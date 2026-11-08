using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Domain.Entities;

namespace NtRadar.Application.Interfaces;

// Lado de leitura das telas (T-407): consultas sem rastreamento (AsNoTracking/projeções) implementadas na Infrastructure.
// Nada que vier daqui pode ser alterado nem gravado (entidades sem o token de concorrência xmin, ver IUnitOfWork).
// A regra dos marcos vigentes (MilestoneTimeline) fica na Application: o repositório só entrega versões e marcos.
public interface INoteReadRepository
{
    Task<NoteCounts> CountAsync(CancellationToken cancellationToken = default);

    // Filtra, ordena e pagina no banco; NTs sem nenhuma versão não aparecem
    Task<NoteSearchPage> SearchAsync(NoteSearchCriteria criteria, CancellationToken cancellationToken = default);

    // NTs com versões e marcos para o cálculo dos marcos vigentes. categoryCodes (maiúsculas) e noteIds restringem;
    // null ou vazio = sem restrição por aquele critério
    Task<IReadOnlyList<NoteMilestoneSource>> ListMilestoneSourcesAsync(
        IReadOnlyCollection<string>? categoryCodes,
        IReadOnlyCollection<Guid>? noteIds,
        CancellationToken cancellationToken = default);

    // Null quando a NT não existe
    Task<NoteDetailData?> GetDetailAsync(Guid technicalNoteId, CancellationToken cancellationToken = default);

    // Análise vigente (maior GeneratedAt) da versão, sem rastreamento; null sem análise
    Task<Analysis?> GetLatestAnalysisAsync(Guid noteVersionId, CancellationToken cancellationToken = default);

    // Null quando o usuário não acompanha a NT
    Task<TrackingData?> GetTrackingAsync(Guid userId, Guid technicalNoteId, CancellationToken cancellationToken = default);

    // Códigos (maiúsculas) das categorias do Perfil do usuário; vazio sem preferências
    Task<IReadOnlyList<string>> ListPreferredCategoryCodesAsync(Guid userId, CancellationToken cancellationToken = default);
}
