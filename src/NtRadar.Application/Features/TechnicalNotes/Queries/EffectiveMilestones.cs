using NtRadar.Application.Common;
using NtRadar.Application.Features.Timeline;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Services;

namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Marcos vigentes (regra MilestoneTimeline da T-102) das NTs lidas pelo INoteReadRepository, usados por Radar,
// Notas, Detalhe e Cronograma. O cálculo é em memória por NT: o banco entrega todas as versões e marcos e a regra do
// domínio decide; para algumas centenas de NTs (poucos milhares de linhas) isso é barato
internal static class EffectiveMilestones
{
    public static IEnumerable<(NoteMilestoneSource Source, Milestone Milestone)> Of(IEnumerable<NoteMilestoneSource> sources)
    {
        return sources.SelectMany(source => MilestoneTimeline.Effective(source.Versions, source.Milestones).Select(milestone => (source, milestone)));
    }

    // Mesma ordem de "mais recente" do MilestoneTimeline: maior PublishedOn e, no empate, maior Version (ordinal)
    public static IOrderedEnumerable<NoteVersion> NewestFirst(IEnumerable<NoteVersion> versions)
    {
        return versions
            .OrderByDescending(version => version.PublishedOn)
            .ThenByDescending(version => version.Version, StringComparer.Ordinal);
    }

    public static TimelineItemDto ToTimelineItem(NoteMilestoneSource source, Milestone milestone, DateOnly today)
    {
        string? version = source.Versions.FirstOrDefault(candidate => candidate.Id == milestone.NoteVersionId)?.Version;

        return new TimelineItemDto(
            milestone.Id,
            milestone.Date,
            milestone.Type,
            milestone.Description,
            milestone.IsManuallyCorrected,
            BrazilCalendar.DaysUntil(milestone.Date, today),
            source.TechnicalNoteId,
            source.Number,
            source.Title,
            source.Category,
            milestone.NoteVersionId,
            version);
    }
}
