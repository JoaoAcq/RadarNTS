using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;

namespace NtRadar.Application.Tests.Fakes;

// Fake do lado de leitura (T-407). A busca não filtra nada: registra os critérios recebidos e devolve SearchResult
// (a filtragem/paginação real é da Infrastructure e é testada lá). Os marcos vêm de Sources, filtrados por categoria e NT
internal sealed class FakeNoteReadRepository : INoteReadRepository
{
    public NoteCounts Counts { get; set; } = new(0, 0, 0, 0);

    public NoteSearchPage SearchResult { get; set; } = new([], 0);

    public List<NoteSearchCriteria> SearchCalls { get; } = [];

    public List<NoteMilestoneSource> Sources { get; } = [];

    public List<(IReadOnlyCollection<string>? CategoryCodes, IReadOnlyCollection<Guid>? NoteIds)> SourceCalls { get; } = [];

    public Dictionary<Guid, NoteDetailData> Details { get; } = [];

    public Dictionary<Guid, Analysis> LatestAnalyses { get; } = [];

    public Dictionary<(Guid UserId, Guid NoteId), TrackingData> Trackings { get; } = [];

    public Dictionary<Guid, List<string>> Preferences { get; } = [];

    public Task<NoteCounts> CountAsync(CancellationToken cancellationToken = default) => Task.FromResult(Counts);

    public Task<NoteSearchPage> SearchAsync(NoteSearchCriteria criteria, CancellationToken cancellationToken = default)
    {
        SearchCalls.Add(criteria);
        return Task.FromResult(SearchResult);
    }

    public Task<IReadOnlyList<NoteMilestoneSource>> ListMilestoneSourcesAsync(
        IReadOnlyCollection<string>? categoryCodes,
        IReadOnlyCollection<Guid>? noteIds,
        CancellationToken cancellationToken = default)
    {
        SourceCalls.Add((categoryCodes, noteIds));

        IReadOnlyList<NoteMilestoneSource> result = Sources
            .Where(source => categoryCodes is not { Count: > 0 } || categoryCodes.Contains(source.Category.Code))
            .Where(source => noteIds is not { Count: > 0 } || noteIds.Contains(source.TechnicalNoteId))
            .ToList();

        return Task.FromResult(result);
    }

    public Task<NoteDetailData?> GetDetailAsync(Guid technicalNoteId, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Details.GetValueOrDefault(technicalNoteId));
    }

    public Task<Analysis?> GetLatestAnalysisAsync(Guid noteVersionId, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(LatestAnalyses.GetValueOrDefault(noteVersionId));
    }

    public Task<TrackingData?> GetTrackingAsync(Guid userId, Guid technicalNoteId, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Trackings.GetValueOrDefault((userId, technicalNoteId)));
    }

    public Task<IReadOnlyList<string>> ListPreferredCategoryCodesAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<string> codes = Preferences.TryGetValue(userId, out List<string>? list) ? list : [];
        return Task.FromResult(codes);
    }
}
