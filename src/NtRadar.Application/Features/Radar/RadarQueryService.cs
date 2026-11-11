using NtRadar.Application.Common;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Application.Features.Timeline;
using NtRadar.Application.Interfaces;

namespace NtRadar.Application.Features.Radar;

// Radar (T-402), só leitura (T-407). Visão global (todas as categorias, sem usuário): contagens do banco, marcos
// vigentes (MilestoneTimeline) de hoje até hoje + 30 dias em Brasília, publicações recentes (a mesma busca da tela
// Notas, ordenada pelas mais recentes: uma por NT, a versão mais recente) e os próximos marcos vigentes
public sealed class RadarQueryService(INoteReadRepository notes, ITechnicalNoteQueryService technicalNotes, TimeProvider timeProvider) : IRadarQueryService
{
    public async Task<RadarSummaryDto> GetRadarSummaryAsync(int recentCount = 6, int upcomingCount = 5, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(recentCount, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(upcomingCount);

        DateOnly today = BrazilCalendar.Today(timeProvider);
        NoteCounts counts = await notes.CountAsync(cancellationToken);

        // Todas as NTs: o KPI dos 30 dias precisa de todos os marcos vigentes
        IReadOnlyList<NoteMilestoneSource> sources = await notes.ListMilestoneSourcesAsync(null, null, cancellationToken);
        List<TimelineItemDto> upcoming =
        [
            .. EffectiveMilestones.DistinctJointNotes(EffectiveMilestones.Of(sources))
                .Where(pair => pair.Milestone.Date >= today)
                .Select(pair => EffectiveMilestones.ToTimelineItem(pair.Source, pair.Milestone, today))
                .OrderBy(item => item.Date)
                .ThenBy(item => item.Type)
                .ThenBy(item => item.NoteNumber, StringComparer.Ordinal),
        ];

        PagedResult<TechnicalNoteListItemDto> recent = await technicalNotes.SearchTechnicalNotesAsync(
            new TechnicalNoteSearchQuery { Order = TechnicalNoteOrder.Recent, Page = 1, PageSize = recentCount },
            cancellationToken);

        RadarKpisDto kpis = new(
            counts.MonitoredNotes,
            counts.CompletedAnalyses,
            upcoming.Count(item => BrazilCalendar.IsWithinUpcomingWindow(item.Date, today)),
            counts.CategoriesCovered,
            counts.TotalCategories);

        return new RadarSummaryDto(kpis, recent.Items, [.. upcoming.Take(upcomingCount)], today);
    }
}
