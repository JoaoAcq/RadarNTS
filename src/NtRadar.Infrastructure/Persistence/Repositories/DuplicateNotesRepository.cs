using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Infrastructure.Persistence.Repositories;

// Manutenção (T-703): retrato só de leitura para o planejamento e cargas rastreadas para juntar duplicatas.
// Rastreado de propósito: marcos, análises e versões têm token de concorrência (xmin), que só existe nas entidades carregadas
public sealed class DuplicateNotesRepository(NtRadarDbContext context) : IDuplicateNotesRepository
{
    public async Task<IReadOnlyList<string>> ListCategoryCodesAsync(CancellationToken cancellationToken = default)
    {
        List<string> codes = await context.Categories.AsNoTracking().Select(category => category.Code).ToListAsync(cancellationToken);
        return codes.Order(StringComparer.Ordinal).ToList();
    }

    public async Task<DuplicateNotesSnapshot> GetSnapshotAsync(string categoryCode, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(categoryCode);

        List<(Guid Id, string Number)> notes = (await (
                from note in context.TechnicalNotes.AsNoTracking()
                join category in context.Categories.AsNoTracking() on note.CategoryId equals category.Id
                where category.Code == categoryCode
                select new { note.Id, note.Number })
            .ToListAsync(cancellationToken))
            .Select(note => (note.Id, note.Number))
            .ToList();
        List<Guid> noteIds = notes.Select(note => note.Id).ToList();

        var trackings = await context.Trackings.AsNoTracking()
            .Where(tracking => noteIds.Contains(tracking.TechnicalNoteId))
            .Select(tracking => new { tracking.TechnicalNoteId, tracking.UserId })
            .ToListAsync(cancellationToken);

        var versions = await context.NoteVersions.AsNoTracking()
            .Where(version => noteIds.Contains(version.TechnicalNoteId))
            .Select(version => new
            {
                version.Id,
                version.TechnicalNoteId,
                version.Version,
                version.PdfSha256,
                version.PublishedOn,
                Completed = version.AnalysisStatus == AnalysisStatus.Completed,
                Milestones = context.Milestones.Count(milestone => milestone.NoteVersionId == version.Id),
                Manual = context.Milestones.Count(milestone => milestone.NoteVersionId == version.Id && milestone.IsManuallyCorrected),
            })
            .ToListAsync(cancellationToken);

        return new DuplicateNotesSnapshot(
            notes.Select(note => new SnapshotNote(
                    note.Id,
                    note.Number,
                    trackings.Where(tracking => tracking.TechnicalNoteId == note.Id).Select(tracking => tracking.UserId).ToList()))
                .ToList(),
            versions.Select(version => new SnapshotVersion(
                    version.Id,
                    version.TechnicalNoteId,
                    version.Version,
                    version.PdfSha256,
                    version.PublishedOn,
                    version.Completed,
                    version.Milestones,
                    version.Manual))
                .ToList());
    }

    public async Task<VersionMergeData?> LoadVersionAsync(Guid noteVersionId, CancellationToken cancellationToken = default)
    {
        NoteVersion? version = await context.NoteVersions.SingleOrDefaultAsync(v => v.Id == noteVersionId, cancellationToken);
        if (version is null)
        {
            return null;
        }

        List<Analysis> analyses = await context.Analyses
            .Where(analysis => analysis.NoteVersionId == noteVersionId)
            .ToListAsync(cancellationToken);
        List<Milestone> milestones = await context.Milestones
            .Where(milestone => milestone.NoteVersionId == noteVersionId)
            .ToListAsync(cancellationToken);
        return new VersionMergeData(version, analyses, milestones);
    }

    public async Task<NoteUserData?> LoadNoteUserDataAsync(Guid technicalNoteId, CancellationToken cancellationToken = default)
    {
        TechnicalNote? note = await context.TechnicalNotes.SingleOrDefaultAsync(n => n.Id == technicalNoteId, cancellationToken);
        if (note is null)
        {
            return null;
        }

        List<Tracking> trackings = await context.Trackings
            .Where(tracking => tracking.TechnicalNoteId == technicalNoteId)
            .ToListAsync(cancellationToken);
        List<Guid> trackingIds = trackings.Select(tracking => tracking.Id).ToList();
        List<Annotation> annotations = await context.Annotations
            .Where(annotation => trackingIds.Contains(annotation.TrackingId))
            .ToListAsync(cancellationToken);
        return new NoteUserData(note, trackings, annotations);
    }

    public async Task<int> CountOtherVersionsAsync(Guid technicalNoteId, IReadOnlyCollection<Guid> excludedVersionIds, CancellationToken cancellationToken = default)
    {
        List<Guid> excluded = excludedVersionIds.ToList();
        return await context.NoteVersions.AsNoTracking()
            .CountAsync(version => version.TechnicalNoteId == technicalNoteId && !excluded.Contains(version.Id), cancellationToken);
    }

    public void Remove(Milestone milestone) => context.Milestones.Remove(milestone);

    public void Remove(Analysis analysis) => context.Analyses.Remove(analysis);

    public void Remove(NoteVersion version) => context.NoteVersions.Remove(version);

    public void Remove(Tracking tracking) => context.Trackings.Remove(tracking);

    public void Remove(TechnicalNote note) => context.TechnicalNotes.Remove(note);
}
