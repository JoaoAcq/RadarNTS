using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Application.Tests.Fakes;

// Fake da junção de duplicatas (T-703): listas em memória; Remove fica pendente e só SaveChangesAsync aplica
// (uma gravação que remove uma versão de FailForVersions falha e descarta o pendente)
internal sealed class FakeDuplicateNotesRepository : IDuplicateNotesRepository, IUnitOfWork
{
    private readonly Dictionary<Guid, string> _categoryOfNote = [];

    private readonly List<object> _pending = [];

    public List<TechnicalNote> Notes { get; } = [];

    public List<NoteVersion> Versions { get; } = [];

    public List<Analysis> Analyses { get; } = [];

    public List<Milestone> Milestones { get; } = [];

    public List<Tracking> Trackings { get; } = [];

    public List<Annotation> Annotations { get; } = [];

    public HashSet<Guid> FailForVersions { get; } = [];

    public int SaveCount { get; private set; }

    public TechnicalNote AddNote(string categoryCode, string number)
    {
        TechnicalNote note = TechnicalNote.Create(number, "NT " + number, Guid.NewGuid());
        Notes.Add(note);
        _categoryOfNote[note.Id] = categoryCode;
        return note;
    }

    // version: valor gravado como está (permite versão não canônica, como nos dados antigos)
    public NoteVersion AddVersion(TechnicalNote note, string? version, string? hash = null, bool analysed = false, int milestones = 0, DateOnly? publishedOn = null)
    {
        NoteVersion noteVersion = NoteVersion.Create(note.Id, "1.00", publishedOn ?? new DateOnly(2026, 1, 1), new Uri("https://example.com/nt.pdf"), hash);
        typeof(NoteVersion).GetProperty(nameof(NoteVersion.Version))!.SetValue(noteVersion, version);
        Versions.Add(noteVersion);
        if (analysed)
        {
            noteVersion.StartAnalysis(DateTimeOffset.UtcNow);
            noteVersion.CompleteAnalysis();
            Analyses.Add(Analysis.Create(noteVersion.Id, "model", "{}", ImpactLevel.Low, DateTimeOffset.UtcNow));
        }

        for (int i = 0; i < milestones; i++)
        {
            Milestones.Add(Milestone.Create(noteVersion.Id, new DateOnly(2026, 12, 1).AddDays(i), MilestoneType.Mandatory, "Marco", null));
        }

        return noteVersion;
    }

    public Milestone AddManualMilestone(NoteVersion version, DateOnly date, MilestoneType type)
    {
        Milestone milestone = Milestone.Create(version.Id, date, type, "Marco", null);
        milestone.Correct(date, type, "Marco manual");
        Milestones.Add(milestone);
        return milestone;
    }

    public Tracking AddTracking(TechnicalNote note, Guid userId, int annotations = 0, TrackingStatus status = TrackingStatus.NotStarted)
    {
        Tracking tracking = Tracking.Create(userId, note.Id);
        tracking.ChangeStatus(status);
        Trackings.Add(tracking);
        for (int i = 0; i < annotations; i++)
        {
            Annotations.Add(Annotation.Create(tracking.Id, $"texto {i}", DateTimeOffset.UtcNow));
        }

        return tracking;
    }

    public Task<IReadOnlyList<string>> ListCategoryCodesAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyList<string>>(_categoryOfNote.Values.Distinct().Order().ToList());
    }

    public Task<DuplicateNotesSnapshot> GetSnapshotAsync(string categoryCode, CancellationToken cancellationToken = default)
    {
        List<TechnicalNote> notes = Notes.Where(n => _categoryOfNote[n.Id] == categoryCode).ToList();
        List<SnapshotNote> snapshotNotes = notes
            .Select(n => new SnapshotNote(n.Id, n.Number, Trackings.Where(t => t.TechnicalNoteId == n.Id).Select(t => t.UserId).ToList()))
            .ToList();
        List<SnapshotVersion> versions = Versions
            .Where(v => notes.Any(n => n.Id == v.TechnicalNoteId))
            .Select(v => new SnapshotVersion(
                v.Id,
                v.TechnicalNoteId,
                v.Version,
                v.PdfSha256,
                v.PublishedOn,
                v.AnalysisStatus == AnalysisStatus.Completed,
                Milestones.Count(m => m.NoteVersionId == v.Id),
                Milestones.Count(m => m.NoteVersionId == v.Id && m.IsManuallyCorrected)))
            .ToList();
        return Task.FromResult(new DuplicateNotesSnapshot(snapshotNotes, versions));
    }

    public Task<VersionMergeData?> LoadVersionAsync(Guid noteVersionId, CancellationToken cancellationToken = default)
    {
        NoteVersion? version = Versions.SingleOrDefault(v => v.Id == noteVersionId);
        VersionMergeData? data = version is null
            ? null
            : new VersionMergeData(
                version,
                Analyses.Where(a => a.NoteVersionId == version.Id).ToList(),
                Milestones.Where(m => m.NoteVersionId == version.Id).ToList());
        return Task.FromResult(data);
    }

    public Task<NoteUserData?> LoadNoteUserDataAsync(Guid technicalNoteId, CancellationToken cancellationToken = default)
    {
        TechnicalNote? note = Notes.SingleOrDefault(n => n.Id == technicalNoteId);
        NoteUserData? data = null;
        if (note is not null)
        {
            List<Tracking> trackings = Trackings.Where(t => t.TechnicalNoteId == note.Id).ToList();
            data = new NoteUserData(note, trackings, Annotations.Where(a => trackings.Any(t => t.Id == a.TrackingId)).ToList());
        }

        return Task.FromResult(data);
    }

    public Task<int> CountOtherVersionsAsync(Guid technicalNoteId, IReadOnlyCollection<Guid> excludedVersionIds, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Versions.Count(v => v.TechnicalNoteId == technicalNoteId && !excludedVersionIds.Contains(v.Id)));
    }

    public void Remove(Milestone milestone) => _pending.Add(milestone);

    public void Remove(Analysis analysis) => _pending.Add(analysis);

    public void Remove(NoteVersion version) => _pending.Add(version);

    public void Remove(Tracking tracking) => _pending.Add(tracking);

    public void Remove(TechnicalNote note) => _pending.Add(note);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SaveCount++;
        if (_pending.OfType<NoteVersion>().Any(v => FailForVersions.Contains(v.Id)))
        {
            _pending.Clear();
            throw new InvalidOperationException("falha simulada");
        }

        // Índice único (NT, Version) do banco, com nulos iguais (AreNullsDistinct false): recusa a gravação inteira
        HashSet<NoteVersion> removing = _pending.OfType<NoteVersion>().ToHashSet();
        if (Versions.Where(v => !removing.Contains(v)).GroupBy(v => (v.TechnicalNoteId, v.Version)).Any(g => g.Count() > 1))
        {
            _pending.Clear();
            throw new InvalidOperationException("índice único (NT, versão) violado");
        }

        foreach (object item in _pending)
        {
            switch (item)
            {
                case Milestone milestone: Milestones.Remove(milestone); break;
                case Analysis analysis: Analyses.Remove(analysis); break;
                case NoteVersion version: Versions.Remove(version); break;
                case Tracking tracking: Trackings.Remove(tracking); break;
                case TechnicalNote note: Notes.Remove(note); break;
            }
        }

        _pending.Clear();
        return Task.CompletedTask;
    }
}
