using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Application.Features.Timeline;

namespace NtRadar.Application.Features.Radar;

// Radar (T-402): KPIs, publicações recentes (uma por NT, a versão mais recente) e a faixa "Próximos marcos"
public sealed record RadarSummaryDto(
    RadarKpisDto Kpis,
    IReadOnlyList<TechnicalNoteListItemDto> RecentPublications,
    IReadOnlyList<TimelineItemDto> UpcomingMilestones,
    DateOnly Today);
