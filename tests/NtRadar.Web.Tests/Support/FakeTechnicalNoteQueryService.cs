using NtRadar.Application.Common;
using NtRadar.Application.Features.TechnicalNotes.Queries;

namespace NtRadar.Web.Tests.Support;

// ITechnicalNoteQueryService de mentira para o Detalhe: devolve o detalhe informado, null (404) ou falha
public sealed class FakeTechnicalNoteQueryService(Func<Guid, Guid?, Task<TechnicalNoteDetailDto?>> handler) : ITechnicalNoteQueryService
{
    public FakeTechnicalNoteQueryService(TechnicalNoteDetailDto? detail) : this((_, _) => Task.FromResult(detail))
    {
    }

    public int Calls { get; private set; }

    public Guid? LastNoteId { get; private set; }

    public Guid? LastVersionId { get; private set; }

    public Guid? LastUserId { get; private set; }

    public Task<PagedResult<TechnicalNoteListItemDto>> SearchTechnicalNotesAsync(TechnicalNoteSearchQuery query, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<TechnicalNoteDetailDto?> GetTechnicalNoteDetailAsync(
        Guid technicalNoteId, Guid? versionId = null, Guid? userId = null, CancellationToken cancellationToken = default)
    {
        Calls++;
        LastNoteId = technicalNoteId;
        LastVersionId = versionId;
        LastUserId = userId;
        return handler(technicalNoteId, versionId);
    }

    public static FakeTechnicalNoteQueryService Failing() =>
        new((_, _) => throw new InvalidOperationException("falha simulada"));
}
