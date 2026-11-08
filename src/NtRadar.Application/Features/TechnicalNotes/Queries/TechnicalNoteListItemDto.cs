using NtRadar.Application.Features.Categories;
using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Item da lista de NTs e card de publicação do Radar (NoteCard): a NT com a sua versão mais recente.
// Impact, Headline e Summary vêm da análise vigente da versão mais recente (null sem análise; Headline/Summary também
// null com conteúdo ilegível); Summary já cortado (TextSnippet). NextMilestone: próximo marco vigente (MilestoneTimeline),
// de hoje em diante. TrackingStatus: acompanhamento do usuário informado (null sem usuário; NotStarted quando ele não
// acompanha a NT)
public sealed record TechnicalNoteListItemDto(
    Guid TechnicalNoteId,
    string Number,
    string Title,
    CategoryDto Category,
    Guid LatestVersionId,
    string? LatestVersion,
    DateOnly PublishedOn,
    AnalysisStatus AnalysisStatus,
    bool RequiresMilestoneReview,
    ImpactLevel? Impact,
    string? Headline,
    string? Summary,
    NextMilestoneDto? NextMilestone,
    TrackingStatus? TrackingStatus,
    int VersionCount);
