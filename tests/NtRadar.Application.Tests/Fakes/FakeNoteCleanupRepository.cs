using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;

namespace NtRadar.Application.Tests.Fakes;

// Fake da limpeza (T-206): guarda as NTs por categoria e registra, em ordem, cada remoção e cada gravação
internal sealed class FakeNoteCleanupRepository : INoteCleanupRepository, IUnitOfWork
{
    private readonly Dictionary<string, List<NoteDeletion>> _byCategory = new(StringComparer.Ordinal);

    // Operações registradas, ex.: "Annotation", "Tracking", ..., "Note:2020.001", "Save"
    public List<string> Operations { get; } = [];

    // NTs cuja gravação deve falhar (por número)
    public HashSet<string> FailSaveFor { get; } = [];

    public List<string> DeletedNumbers { get; } = [];

    // Simula dados de usuários criados depois da listagem: ListNotesAsync informa 0/0, mas a carga para remoção traz tudo
    public bool StaleListing { get; set; }

    public NoteDeletion AddNote(string categoryCode, string number, int versions = 1, int trackings = 0, int annotations = 0)
    {
        TechnicalNote note = TechnicalNote.Create(number, "NT " + number, Guid.NewGuid());
        List<NoteVersion> versionList = Enumerable.Range(0, versions)
            .Select(i => NoteVersion.Create(note.Id, $"1.0{i}", new DateOnly(2026, 1, 1), new Uri("https://example.com/nt.pdf"), null))
            .ToList();
        List<Analysis> analyses = versionList
            .Select(v => Analysis.Create(v.Id, "model", "{}", NtRadar.Domain.Enums.ImpactLevel.Low, DateTimeOffset.UtcNow))
            .ToList();
        List<Milestone> milestones = versionList
            .Select(v => Milestone.Create(v.Id, new DateOnly(2026, 12, 1), NtRadar.Domain.Enums.MilestoneType.Mandatory, "Marco", null))
            .ToList();
        List<Tracking> trackingList = Enumerable.Range(0, trackings).Select(_ => Tracking.Create(Guid.NewGuid(), note.Id)).ToList();
        List<Annotation> annotationList = trackingList
            .SelectMany(t => Enumerable.Range(0, annotations).Select(_ => Annotation.Create(t.Id, "texto", DateTimeOffset.UtcNow)))
            .ToList();

        NoteDeletion deletion = new(note, versionList, analyses, milestones, trackingList, annotationList);
        if (!_byCategory.TryGetValue(categoryCode, out List<NoteDeletion>? list))
        {
            _byCategory[categoryCode] = list = [];
        }

        list.Add(deletion);
        return deletion;
    }

    public Task<IReadOnlyList<StoredNote>> ListNotesAsync(string categoryCode, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<StoredNote> notes = _byCategory.TryGetValue(categoryCode, out List<NoteDeletion>? list)
            ? list.Select(d => new StoredNote(d.Note.Id, d.Note.Number, d.Note.Title, StaleListing ? 0 : d.Trackings.Count, StaleListing ? 0 : d.Annotations.Count)).ToList()
            : [];
        return Task.FromResult(notes);
    }

    public Task<NoteDeletion?> LoadForDeletionAsync(Guid technicalNoteId, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_byCategory.Values.SelectMany(l => l).SingleOrDefault(d => d.Note.Id == technicalNoteId));
    }

    public void Remove(Annotation annotation) => Operations.Add("Annotation");

    public void Remove(Tracking tracking) => Operations.Add("Tracking");

    public void Remove(Milestone milestone) => Operations.Add("Milestone");

    public void Remove(Analysis analysis) => Operations.Add("Analysis");

    public void Remove(NoteVersion version) => Operations.Add("Version");

    public void Remove(TechnicalNote note) => Operations.Add("Note:" + note.Number);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Operations.Add("Save");
        string? removed = Operations.AsEnumerable().Reverse().FirstOrDefault(o => o.StartsWith("Note:", StringComparison.Ordinal))?[5..];
        if (removed is not null && FailSaveFor.Contains(removed))
        {
            throw new InvalidOperationException("falha simulada");
        }

        if (removed is not null)
        {
            DeletedNumbers.Add(removed);
        }

        return Task.CompletedTask;
    }
}
