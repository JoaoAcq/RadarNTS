using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;
using NtRadar.Infrastructure.Persistence;
using NtRadar.Infrastructure.Persistence.Repositories;

namespace NtRadar.Infrastructure.Tests.Persistence.Repositories;

// Repositório da junção de duplicatas (T-703), com o provedor InMemory
public sealed class DuplicateNotesRepositoryTests : IDisposable
{
    private static readonly string Hash = new('a', 64);

    private readonly NtRadarDbContext _context;

    private readonly DuplicateNotesRepository _repository;

    public DuplicateNotesRepositoryTests()
    {
        _context = new NtRadarDbContext(new DbContextOptionsBuilder<NtRadarDbContext>()
            .UseInMemoryDatabase($"ntradar-duplicates-{Guid.NewGuid()}")
            .Options);
        _context.Database.EnsureCreated();
        _repository = new DuplicateNotesRepository(_context);
    }

    public void Dispose() => _context.Dispose();

    private Category Category() => _context.Categories.OrderBy(c => c.Code).First();

    private TechnicalNote AddNote(Category category, string number)
    {
        TechnicalNote note = TechnicalNote.Create(number, "NT " + number, category.Id);
        _context.Add(note);
        return note;
    }

    private NoteVersion AddVersion(TechnicalNote note, string? version, string? hash = null, bool analysed = false)
    {
        NoteVersion noteVersion = NoteVersion.Create(note.Id, "1.00", new DateOnly(2026, 1, 1), new Uri("https://example.com/a.pdf"), hash);
        typeof(NoteVersion).GetProperty(nameof(NoteVersion.Version))!.SetValue(noteVersion, version);
        if (analysed)
        {
            noteVersion.StartAnalysis(DateTimeOffset.UtcNow);
            noteVersion.CompleteAnalysis();
        }

        _context.Add(noteVersion);
        return noteVersion;
    }

    [Fact]
    public async Task ListCategoryCodesAsync_ReturnsSeededCodes()
    {
        IReadOnlyList<string> codes = await _repository.ListCategoryCodesAsync();

        Assert.Contains("NFE", codes);
        Assert.Equal(codes.Order().ToList(), codes);
    }

    [Fact]
    public async Task GetSnapshotAsync_ReturnsNotesVersionsAndCountsOfTheCategoryOnly()
    {
        Category category = Category();
        Category other = _context.Categories.Where(c => c.Id != category.Id).First();
        TechnicalNote note = AddNote(category, "2026.001");
        NoteVersion version = AddVersion(note, "1.0", Hash, analysed: true);
        _context.Add(Milestone.Create(version.Id, new DateOnly(2027, 1, 1), MilestoneType.Mandatory, "a", null));
        Milestone manual = Milestone.Create(version.Id, new DateOnly(2027, 2, 1), MilestoneType.Production, "b", null);
        manual.Correct(new DateOnly(2027, 2, 1), MilestoneType.Production, "b");
        _context.Add(manual);
        Guid user = Guid.NewGuid();
        _context.Add(Tracking.Create(user, note.Id));
        AddVersion(AddNote(other, "2026.002"), "1.00");
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        DuplicateNotesSnapshot snapshot = await _repository.GetSnapshotAsync(category.Code);

        SnapshotNote snapshotNote = Assert.Single(snapshot.Notes);
        Assert.Equal("2026.001", snapshotNote.Number);
        Assert.Equal([user], snapshotNote.TrackingUserIds);
        SnapshotVersion snapshotVersion = Assert.Single(snapshot.Versions);
        Assert.Equal((version.Id, "1.0", Hash, true, 2, 1), (snapshotVersion.Id, snapshotVersion.Version, snapshotVersion.PdfSha256, snapshotVersion.HasCompletedAnalysis, snapshotVersion.MilestoneCount, snapshotVersion.ManualMilestoneCount));
    }

    [Fact]
    public async Task LoadVersionAsync_ReturnsTrackedVersionWithAnalysesAndMilestones()
    {
        TechnicalNote note = AddNote(Category(), "2026.001");
        NoteVersion version = AddVersion(note, "1.00");
        _context.Add(Analysis.Create(version.Id, "model", "{}", ImpactLevel.Low, DateTimeOffset.UtcNow));
        _context.Add(Milestone.Create(version.Id, new DateOnly(2027, 1, 1), MilestoneType.Mandatory, "a", null));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        VersionMergeData? data = await _repository.LoadVersionAsync(version.Id);

        Assert.NotNull(data);
        Assert.Single(data.Analyses);
        Assert.Single(data.Milestones);
        Assert.Equal(EntityState.Unchanged, _context.Entry(data.Version).State);
        Assert.Null(await _repository.LoadVersionAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task LoadNoteUserDataAsync_ReturnsTrackingsAndAnnotations()
    {
        TechnicalNote note = AddNote(Category(), "2026.001");
        Tracking tracking = Tracking.Create(Guid.NewGuid(), note.Id);
        _context.Add(tracking);
        _context.Add(Annotation.Create(tracking.Id, "texto", DateTimeOffset.UtcNow));
        _context.Add(Tracking.Create(Guid.NewGuid(), AddNote(Category(), "2026.002").Id));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        NoteUserData? data = await _repository.LoadNoteUserDataAsync(note.Id);

        Assert.NotNull(data);
        Assert.Single(data.Trackings);
        Assert.Single(data.Annotations);
        Assert.Null(await _repository.LoadNoteUserDataAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task CountOtherVersionsAsync_ExcludesTheGivenVersions()
    {
        TechnicalNote note = AddNote(Category(), "2026.001");
        NoteVersion first = AddVersion(note, "1.00");
        AddVersion(note, "2.00");
        await _context.SaveChangesAsync();

        Assert.Equal(1, await _repository.CountOtherVersionsAsync(note.Id, [first.Id]));
        Assert.Equal(2, await _repository.CountOtherVersionsAsync(note.Id, []));
    }

    [Fact]
    public async Task MergeScenario_MovesTrackingAndDeletesDuplicateNoteAndVersionWithDependents()
    {
        Category category = Category();
        TechnicalNote keeperNote = AddNote(category, "2026.001");
        NoteVersion keeper = AddVersion(keeperNote, "1.00", Hash, analysed: true);
        TechnicalNote dupNote = AddNote(category, "2026.002");
        NoteVersion dup = AddVersion(dupNote, "1.0", Hash);
        _context.Add(Analysis.Create(dup.Id, "model", "{}", ImpactLevel.Low, DateTimeOffset.UtcNow));
        _context.Add(Milestone.Create(dup.Id, new DateOnly(2027, 1, 1), MilestoneType.Mandatory, "a", null));
        Tracking tracking = Tracking.Create(Guid.NewGuid(), dupNote.Id);
        _context.Add(tracking);
        _context.Add(Annotation.Create(tracking.Id, "texto", DateTimeOffset.UtcNow));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        VersionMergeData dupData = (await _repository.LoadVersionAsync(dup.Id))!;
        NoteUserData dupNoteData = (await _repository.LoadNoteUserDataAsync(dupNote.Id))!;
        foreach (Milestone milestone in dupData.Milestones) { _repository.Remove(milestone); }
        foreach (var analysis in dupData.Analyses) { _repository.Remove(analysis); }
        _repository.Remove(dupData.Version);
        dupNoteData.Trackings[0].MoveToNote(keeperNote.Id);
        _repository.Remove(dupNoteData.Note);
        await new UnitOfWork(_context).SaveChangesAsync();
        _context.ChangeTracker.Clear();

        Assert.Equal([keeper.Id], await _context.NoteVersions.Select(v => v.Id).ToListAsync());
        Assert.DoesNotContain(await _context.TechnicalNotes.ToListAsync(), n => n.Id == dupNote.Id);
        Assert.Equal(keeperNote.Id, (await _context.Trackings.SingleAsync()).TechnicalNoteId);
        Assert.Single(await _context.Annotations.ToListAsync());
        Assert.Empty(await _context.Analyses.Where(a => a.NoteVersionId == dup.Id).ToListAsync());
        Assert.Empty(await _context.Milestones.ToListAsync());
    }
}
