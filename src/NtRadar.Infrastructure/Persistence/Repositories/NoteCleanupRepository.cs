using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;

namespace NtRadar.Infrastructure.Persistence.Repositories;

// Manutenção (T-206): carga rastreada de tudo o que depende de uma NT, para apagar na ordem das chaves estrangeiras.
// Rastreado de propósito: marcos, análises e versões têm token de concorrência (xmin), que só existe nas entidades carregadas
public sealed class NoteCleanupRepository(NtRadarDbContext context) : INoteCleanupRepository
{
    public async Task<IReadOnlyList<StoredNote>> ListNotesAsync(string categoryCode, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(categoryCode);

        return await (
                from note in context.TechnicalNotes.AsNoTracking()
                join category in context.Categories.AsNoTracking() on note.CategoryId equals category.Id
                where category.Code == categoryCode
                select new StoredNote(
                    note.Id,
                    note.Number,
                    note.Title,
                    context.Trackings.Count(tracking => tracking.TechnicalNoteId == note.Id),
                    context.Annotations.Count(annotation => context.Trackings.Any(
                        tracking => tracking.Id == annotation.TrackingId && tracking.TechnicalNoteId == note.Id))))
            .ToListAsync(cancellationToken);
    }

    public async Task<NoteDeletion?> LoadForDeletionAsync(Guid technicalNoteId, CancellationToken cancellationToken = default)
    {
        TechnicalNote? note = await context.TechnicalNotes.SingleOrDefaultAsync(n => n.Id == technicalNoteId, cancellationToken);
        if (note is null)
        {
            return null;
        }

        List<NoteVersion> versions = await context.NoteVersions
            .Where(version => version.TechnicalNoteId == technicalNoteId)
            .ToListAsync(cancellationToken);
        List<Guid> versionIds = versions.Select(version => version.Id).ToList();

        List<Analysis> analyses = await context.Analyses
            .Where(analysis => versionIds.Contains(analysis.NoteVersionId))
            .ToListAsync(cancellationToken);
        List<Milestone> milestones = await context.Milestones
            .Where(milestone => versionIds.Contains(milestone.NoteVersionId))
            .ToListAsync(cancellationToken);
        List<Tracking> trackings = await context.Trackings
            .Where(tracking => tracking.TechnicalNoteId == technicalNoteId)
            .ToListAsync(cancellationToken);
        List<Guid> trackingIds = trackings.Select(tracking => tracking.Id).ToList();
        List<Annotation> annotations = await context.Annotations
            .Where(annotation => trackingIds.Contains(annotation.TrackingId))
            .ToListAsync(cancellationToken);

        return new NoteDeletion(note, versions, analyses, milestones, trackings, annotations);
    }

    public void Remove(Annotation annotation) => context.Annotations.Remove(annotation);

    public void Remove(Tracking tracking) => context.Trackings.Remove(tracking);

    public void Remove(Milestone milestone) => context.Milestones.Remove(milestone);

    public void Remove(Analysis analysis) => context.Analyses.Remove(analysis);

    public void Remove(NoteVersion version) => context.NoteVersions.Remove(version);

    public void Remove(TechnicalNote note) => context.TechnicalNotes.Remove(note);
}
