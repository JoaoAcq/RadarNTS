using NtRadar.Application.Common;
using NtRadar.Application.Features.TechnicalNotes.Queries;

namespace NtRadar.Web.Tests.Support;

// ITechnicalNoteQueryService de mentira para o Detalhe: devolve o detalhe informado, null (404) ou falha
public sealed class FakeTechnicalNoteQueryService(Func<Guid, Guid?, Task<TechnicalNoteDetailDto?>> handler) : ITechnicalNoteQueryService
{
    public FakeTechnicalNoteQueryService(TechnicalNoteDetailDto? detail) : this((_, _) => Task.FromResult(detail))
    {
    }

    // Quando definido, o detalhe depende do usuário que consulta (testes de isolamento das anotações privadas)
    public Func<Guid?, TechnicalNoteDetailDto?>? ByUser { get; init; }

    public int Calls { get; private set; }

    public Guid? LastNoteId { get; private set; }

    public Guid? LastVersionId { get; private set; }

    public Guid? LastUserId { get; private set; }

    // Busca da lista (T-403): sem handler, a busca não é suportada (testes do Detalhe)
    public Func<TechnicalNoteSearchQuery, Task<PagedResult<TechnicalNoteListItemDto>>>? SearchHandler { get; init; }

    public int SearchCalls { get; private set; }

    public TechnicalNoteSearchQuery? LastSearch { get; private set; }

    public Task<PagedResult<TechnicalNoteListItemDto>> SearchTechnicalNotesAsync(TechnicalNoteSearchQuery query, CancellationToken cancellationToken = default)
    {
        SearchCalls++;
        LastSearch = query;
        return SearchHandler is null ? throw new NotSupportedException() : SearchHandler(query);
    }

    public static FakeTechnicalNoteQueryService ForSearch(PagedResult<TechnicalNoteListItemDto> result) =>
        new((TechnicalNoteDetailDto?)null) { SearchHandler = _ => Task.FromResult(result) };

    public static FakeTechnicalNoteQueryService FailingSearch() =>
        new((TechnicalNoteDetailDto?)null) { SearchHandler = _ => throw new InvalidOperationException("falha simulada") };

    public Task<TechnicalNoteDetailDto?> GetTechnicalNoteDetailAsync(
        Guid technicalNoteId, Guid? versionId = null, Guid? userId = null, CancellationToken cancellationToken = default)
    {
        Calls++;
        LastNoteId = technicalNoteId;
        LastVersionId = versionId;
        LastUserId = userId;
        return ByUser is null ? handler(technicalNoteId, versionId) : Task.FromResult(ByUser(userId));
    }

    public static FakeTechnicalNoteQueryService Failing() =>
        new((_, _) => throw new InvalidOperationException("falha simulada"));
}
