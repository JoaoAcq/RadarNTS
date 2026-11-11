using NtRadar.Application.Common;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Application.Interfaces;

namespace NtRadar.Application.Features.Timeline;

// Cronograma (T-405), só leitura (T-407): só marcos vigentes (MilestoneTimeline, uma NT por vez), nunca os de versões
// substituídas. "Hoje" é a data em Brasília (BrazilCalendar). KPIs sobre categorias e tipo filtrados, sem o período
// (clicar num KPI aplica o período). Ordem pronta para agrupar por mês: crescente, exceto Past (mais recente primeiro)
public sealed class TimelineQueryService(INoteReadRepository notes, TimeProvider timeProvider) : ITimelineQueryService
{
    public async Task<TimelineDto> GetTimelineAsync(TimelineQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        (IReadOnlyList<string> categoryCodes, bool usesPreferences) = await ResolveCategoriesAsync(query, cancellationToken);

        DateOnly today = BrazilCalendar.Today(timeProvider);
        IReadOnlyList<NoteMilestoneSource> sources = await notes.ListMilestoneSourcesAsync(categoryCodes, null, cancellationToken);

        List<TimelineItemDto> found =
        [
            .. EffectiveMilestones.DistinctJointNotes(EffectiveMilestones.Of(sources))
                .Where(pair => query.Type is null || pair.Milestone.Type == query.Type)
                .Select(pair => EffectiveMilestones.ToTimelineItem(pair.Source, pair.Milestone, today)),
        ];

        TimelineKpisDto kpis = new(
            found.Count,
            found.Count(item => BrazilCalendar.IsWithinUpcomingWindow(item.Date, today)),
            found.Count(item => item.Date >= today),
            found.Count(item => item.Date < today));

        IEnumerable<TimelineItemDto> items = query.Period switch
        {
            TimelinePeriod.Past => found.Where(item => item.Date < today).OrderByDescending(item => item.Date).ThenBy(item => item.Type),
            TimelinePeriod.All => Ascending(found),
            TimelinePeriod.Next30Days => Ascending(found.Where(item => BrazilCalendar.IsWithinUpcomingWindow(item.Date, today))),
            _ => Ascending(found.Where(item => item.Date >= today)),
        };

        return new TimelineDto(kpis, [.. items], categoryCodes, usesPreferences, today);
    }

    private static IEnumerable<TimelineItemDto> Ascending(IEnumerable<TimelineItemDto> items)
    {
        return items.OrderBy(item => item.Date).ThenBy(item => item.Type).ThenBy(item => item.NoteNumber, StringComparer.Ordinal);
    }

    // Categorias informadas valem; senão as do Perfil (com usuário); senão todas (lista vazia)
    private async Task<(IReadOnlyList<string> Codes, bool UsesPreferences)> ResolveCategoriesAsync(TimelineQuery query, CancellationToken cancellationToken)
    {
        if (query.IncludeAllCategories)
        {
            return ([], false);
        }

        IReadOnlyList<string> explicitCodes = TechnicalNoteQueryService.NormalizeCategoryCodes(query.CategoryCodes);
        if (explicitCodes.Count > 0 || query.UserId is not { } userId)
        {
            return (explicitCodes, false);
        }

        IReadOnlyList<string> preferred = TechnicalNoteQueryService.NormalizeCategoryCodes(
            [.. await notes.ListPreferredCategoryCodesAsync(userId, cancellationToken)]);

        return (preferred, preferred.Count > 0);
    }
}
