using NtRadar.Application.Common;

namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Consultas das telas Notas Técnicas (T-403) e Detalhe (T-404); interface para os testes de componente (bUnit)
public interface ITechnicalNoteQueryService
{
    Task<PagedResult<TechnicalNoteListItemDto>> SearchTechnicalNotesAsync(TechnicalNoteSearchQuery query, CancellationToken cancellationToken = default);

    // Null quando a NT não existe ou a versão pedida não é dela (a tela mostra 404). versionId nulo = versão mais recente;
    // userId nulo = sem acompanhamento (Tracking null)
    Task<TechnicalNoteDetailDto?> GetTechnicalNoteDetailAsync(
        Guid technicalNoteId,
        Guid? versionId = null,
        Guid? userId = null,
        CancellationToken cancellationToken = default);
}
