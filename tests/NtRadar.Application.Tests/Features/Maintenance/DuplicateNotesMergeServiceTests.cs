using Microsoft.Extensions.Logging.Abstractions;
using NtRadar.Application.Features.Maintenance;
using NtRadar.Application.Tests.Fakes;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;
using NtRadar.Domain.Services;

namespace NtRadar.Application.Tests.Features.Maintenance;

// Junção de duplicatas (T-703)
public sealed class DuplicateNotesMergeServiceTests
{
    private static readonly string HashX = new('a', 64);
    private static readonly string HashY = new('b', 64);

    private readonly FakeDuplicateNotesRepository _repository = new();

    private DuplicateNotesMergeService CreateService()
    {
        return new DuplicateNotesMergeService(_repository, _repository, NullLogger<DuplicateNotesMergeService>.Instance);
    }

    [Fact]
    public async Task RunAsync_NonCanonicalVersion_IsRewrittenWithoutTouchingHashOrAnalysis()
    {
        TechnicalNote note = _repository.AddNote("NFE", "2026.001");
        NoteVersion version = _repository.AddVersion(note, "v1.0", HashX, analysed: true);

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: false);

        Assert.Equal("1.00", version.Version);
        Assert.Equal(HashX, version.PdfSha256);
        Assert.Equal(AnalysisStatus.Completed, version.AnalysisStatus);
        Assert.Equal(1, summary.TotalCanonicalized);
        Assert.Equal(0, summary.TotalMergedVersions);
        Assert.False(summary.HasProblems);
    }

    [Fact]
    public async Task RunAsync_CanonicalVersions_DoNothing()
    {
        TechnicalNote note = _repository.AddNote("NFE", "2026.001");
        _repository.AddVersion(note, "1.00", HashX);
        _repository.AddVersion(note, "1.01", HashY);

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: false);

        Assert.Equal(0, _repository.SaveCount);
        Assert.Equal(0, summary.TotalCanonicalized + summary.TotalMergedVersions);
    }

    [Fact]
    public async Task RunAsync_SameNoteSameCanonicalVersion_KeepsTheAnalysedOne()
    {
        TechnicalNote note = _repository.AddNote("NFE", "2026.001");
        NoteVersion plain = _repository.AddVersion(note, "1.0", milestones: 3);
        NoteVersion analysed = _repository.AddVersion(note, "1.00", analysed: true, milestones: 1);

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: false);

        Assert.Same(analysed, Assert.Single(_repository.Versions));
        Assert.DoesNotContain(plain, _repository.Versions);
        Assert.Single(_repository.Analyses);
        Assert.Single(_repository.Milestones);
        Assert.Equal(analysed.Id, _repository.Milestones[0].NoteVersionId);
        Assert.Equal(1, summary.TotalMergedVersions);
        Assert.Equal(0, summary.TotalDeletedNotes);
        Assert.Contains(note, _repository.Notes);
    }

    [Fact]
    public async Task RunAsync_SameNoteDuplicate_KeeperIsCanonicalizedInTheSameGroup()
    {
        TechnicalNote note = _repository.AddNote("NFE", "2026.001");
        NoteVersion keeper = _repository.AddVersion(note, "1.0", analysed: true);
        _repository.AddVersion(note, "v1.00");

        await CreateService().RunAsync(dryRun: false);

        Assert.Equal("1.00", keeper.Version);
        Assert.Equal(1, _repository.SaveCount);
    }

    [Fact]
    public async Task RunAsync_NoAnalysis_KeepsTheOneWithMostMilestonesThenTheOldest()
    {
        TechnicalNote note = _repository.AddNote("NFE", "2026.001");
        NoteVersion few = _repository.AddVersion(note, "1.0", milestones: 1);
        NoteVersion many = _repository.AddVersion(note, "1.00", milestones: 2);
        TechnicalNote other = _repository.AddNote("NFE", "2026.002");
        NoteVersion newer = _repository.AddVersion(other, "1.00", HashX, publishedOn: new DateOnly(2026, 5, 1));
        NoteVersion older = _repository.AddVersion(other, "1.01", HashX, publishedOn: new DateOnly(2026, 3, 1));

        await CreateService().RunAsync(dryRun: false);

        Assert.Contains(many, _repository.Versions);
        Assert.DoesNotContain(few, _repository.Versions);
        Assert.Contains(older, _repository.Versions);
        Assert.DoesNotContain(newer, _repository.Versions);
    }

    [Fact]
    public async Task RunAsync_NullHash_IsNotGrouped()
    {
        TechnicalNote a = _repository.AddNote("NFE", "2026.001");
        TechnicalNote b = _repository.AddNote("NFE", "2026.002");
        _repository.AddVersion(a, "1.00");
        _repository.AddVersion(b, "1.00");

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: false);

        Assert.Equal(2, _repository.Versions.Count);
        Assert.Equal(0, summary.TotalMergedVersions);
    }

    [Fact]
    public async Task RunAsync_SameHashInOtherCategory_IsNotMerged()
    {
        _repository.AddVersion(_repository.AddNote("NFE", "2026.001"), "1.00", HashX);
        _repository.AddVersion(_repository.AddNote("CTE", "2026.001"), "1.00", HashX);

        await CreateService().RunAsync(dryRun: false);

        Assert.Equal(2, _repository.Versions.Count);
    }

    [Fact]
    public async Task RunAsync_CrossNoteHashDuplicate_MergesDeletesEmptyNoteAndMovesTrackings()
    {
        Guid user = Guid.NewGuid();
        TechnicalNote keeperNote = _repository.AddNote("NFE", "2026.001");
        NoteVersion keeper = _repository.AddVersion(keeperNote, "1.00", HashX, analysed: true);
        TechnicalNote dupNote = _repository.AddNote("NFE", "2026.001-b");
        NoteVersion dup = _repository.AddVersion(dupNote, "1.00", HashX, milestones: 2);
        Tracking tracking = _repository.AddTracking(dupNote, user, annotations: 2, status: TrackingStatus.InProgress);

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: false);

        Assert.Same(keeper, Assert.Single(_repository.Versions));
        Assert.DoesNotContain(dupNote, _repository.Notes);
        Assert.Contains(keeperNote, _repository.Notes);
        Assert.Equal(keeperNote.Id, tracking.TechnicalNoteId);
        Assert.Contains(tracking, _repository.Trackings);
        Assert.Equal(2, _repository.Annotations.Count);
        Assert.Empty(_repository.Milestones);
        Assert.Equal((1, 1), (summary.TotalMergedVersions, summary.TotalDeletedNotes));
        Assert.False(summary.HasProblems);
        Assert.DoesNotContain(dup, _repository.Versions);
    }

    [Fact]
    public async Task RunAsync_BothUsersHaveTrackings_WithoutForce_SkipsAndReports()
    {
        Guid user = Guid.NewGuid();
        TechnicalNote keeperNote = _repository.AddNote("NFE", "2026.001");
        _repository.AddVersion(keeperNote, "1.00", HashX, analysed: true);
        TechnicalNote dupNote = _repository.AddNote("NFE", "2026.002");
        _repository.AddVersion(dupNote, "1.00", HashX);
        _repository.AddTracking(keeperNote, user);
        _repository.AddTracking(dupNote, user, annotations: 1);

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: false);

        Assert.Equal(2, _repository.Versions.Count);
        Assert.Equal(2, _repository.Notes.Count);
        Assert.Equal(0, _repository.SaveCount);
        CategoryMergeResult result = Assert.Single(summary.Categories);
        string skipped = Assert.Single(result.SkippedMerges);
        Assert.Contains("--force", skipped);
        Assert.True(summary.HasProblems);
    }

    [Fact]
    public async Task RunAsync_BothUsersHaveTrackings_WithForce_KeepsKeeperStatusAndMovesAnnotations()
    {
        Guid user = Guid.NewGuid();
        TechnicalNote keeperNote = _repository.AddNote("NFE", "2026.001");
        _repository.AddVersion(keeperNote, "1.00", HashX, analysed: true);
        TechnicalNote dupNote = _repository.AddNote("NFE", "2026.002");
        _repository.AddVersion(dupNote, "1.00", HashX);
        Tracking keeperTracking = _repository.AddTracking(keeperNote, user, status: TrackingStatus.Implemented);
        Tracking dupTracking = _repository.AddTracking(dupNote, user, annotations: 2, status: TrackingStatus.InProgress);

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: false, new DuplicateNotesMergeOptions(Force: true));

        Assert.Same(keeperTracking, Assert.Single(_repository.Trackings));
        Assert.Equal(TrackingStatus.Implemented, keeperTracking.Status);
        Assert.Equal(2, _repository.Annotations.Count(a => a.TrackingId == keeperTracking.Id));
        Assert.DoesNotContain(dupTracking, _repository.Trackings);
        Assert.DoesNotContain(dupNote, _repository.Notes);
        Assert.False(summary.HasProblems);
    }

    [Fact]
    public async Task RunAsync_DifferentUsersTrackings_DoNotNeedForce()
    {
        TechnicalNote keeperNote = _repository.AddNote("NFE", "2026.001");
        _repository.AddVersion(keeperNote, "1.00", HashX, analysed: true);
        TechnicalNote dupNote = _repository.AddNote("NFE", "2026.002");
        _repository.AddVersion(dupNote, "1.00", HashX);
        _repository.AddTracking(keeperNote, Guid.NewGuid());
        Tracking moved = _repository.AddTracking(dupNote, Guid.NewGuid());

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: false);

        Assert.Equal(keeperNote.Id, moved.TechnicalNoteId);
        Assert.Equal(2, _repository.Trackings.Count);
        Assert.False(summary.HasProblems);
    }

    [Fact]
    public async Task RunAsync_DuplicateNoteWithOtherVersions_IsNeverDeleted()
    {
        TechnicalNote keeperNote = _repository.AddNote("NFE", "2026.001");
        _repository.AddVersion(keeperNote, "1.00", HashX, analysed: true);
        TechnicalNote dupNote = _repository.AddNote("NFE", "2026.002");
        _repository.AddVersion(dupNote, "1.00", HashX);
        NoteVersion other = _repository.AddVersion(dupNote, "2.00", HashY);
        Tracking tracking = _repository.AddTracking(dupNote, Guid.NewGuid());

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: false);

        Assert.Contains(dupNote, _repository.Notes);
        Assert.Contains(other, _repository.Versions);
        Assert.Equal(dupNote.Id, tracking.TechnicalNoteId);
        Assert.Equal(0, summary.TotalDeletedNotes);
        Assert.Equal(1, summary.TotalMergedVersions);
    }

    [Fact]
    public async Task RunAsync_ManualMilestonesOnDuplicate_WithoutForce_SkipsMerge()
    {
        TechnicalNote note = _repository.AddNote("NFE", "2026.001");
        _repository.AddVersion(note, "1.00", analysed: true);
        NoteVersion dup = _repository.AddVersion(note, "1.0");
        _repository.AddManualMilestone(dup, new DateOnly(2027, 1, 1), MilestoneType.Production);

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: false);

        Assert.Equal(2, _repository.Versions.Count);
        Assert.Single(_repository.Milestones);
        Assert.Equal(0, _repository.SaveCount);
        Assert.Contains("marcos manuais", Assert.Single(Assert.Single(summary.Categories).SkippedMerges));
        Assert.True(summary.HasProblems);
    }

    [Fact]
    public async Task RunAsync_ManualMilestonesOnDuplicate_WithForce_MovesOnlyThoseMissingOnKeeper()
    {
        TechnicalNote note = _repository.AddNote("NFE", "2026.001");
        NoteVersion keeper = _repository.AddVersion(note, "1.00", analysed: true);
        NoteVersion dup = _repository.AddVersion(note, "1.0");
        DateOnly same = new(2027, 1, 1);
        _repository.Milestones.Add(Milestone.Create(keeper.Id, same, MilestoneType.Production, "do keeper", null));
        Milestone clash = _repository.AddManualMilestone(dup, same, MilestoneType.Production);
        Milestone fresh = _repository.AddManualMilestone(dup, new DateOnly(2027, 2, 1), MilestoneType.Mandatory);

        await CreateService().RunAsync(dryRun: false, new DuplicateNotesMergeOptions(Force: true));

        Assert.Same(keeper, Assert.Single(_repository.Versions));
        Assert.Equal(keeper.Id, fresh.NoteVersionId);
        Assert.Contains(fresh, _repository.Milestones);
        Assert.DoesNotContain(clash, _repository.Milestones);
        Assert.Equal(2, _repository.Milestones.Count);
    }

    [Fact]
    public async Task RunAsync_MoreMergesThanMax_SkipsTheWholeCategory()
    {
        TechnicalNote note = _repository.AddNote("NFE", "2026.001");
        _repository.AddVersion(note, "1.0", milestones: 1);
        _repository.AddVersion(note, "1.00");
        TechnicalNote b = _repository.AddNote("NFE", "2026.002");
        _repository.AddVersion(b, "2.0");
        _repository.AddVersion(b, "2.00");
        TechnicalNote c = _repository.AddNote("NFE", "2026.003");
        _repository.AddVersion(c, "3.0");
        _repository.AddVersion(c, "3.00");

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: false, new DuplicateNotesMergeOptions(MaxMerges: 2));

        Assert.Equal(6, _repository.Versions.Count);
        Assert.Equal(0, _repository.SaveCount);
        CategoryMergeResult result = Assert.Single(summary.Categories);
        Assert.True(result.Skipped);
        Assert.Contains("--max-merges", result.SkippedReason);
        Assert.Equal(3, result.PlannedMerges);
        Assert.True(summary.HasProblems);
    }

    [Fact]
    public async Task RunAsync_DryRun_PlansEverythingAndSavesNothing()
    {
        TechnicalNote keeperNote = _repository.AddNote("NFE", "2026.001");
        NoteVersion canonical = _repository.AddVersion(keeperNote, "1.0", HashX, analysed: true);
        TechnicalNote dupNote = _repository.AddNote("NFE", "2026.002");
        _repository.AddVersion(dupNote, "1.00", HashX);
        TechnicalNote lone = _repository.AddNote("NFE", "2026.003");
        NoteVersion nonCanonical = _repository.AddVersion(lone, "v2.0", HashY);

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: true);

        Assert.Equal(0, _repository.SaveCount);
        Assert.Equal(3, _repository.Versions.Count);
        Assert.Equal(3, _repository.Notes.Count);
        Assert.Equal("1.0", canonical.Version);
        Assert.Equal("v2.0", nonCanonical.Version);
        CategoryMergeResult result = Assert.Single(summary.Categories);
        Assert.Equal((2, 1, 1), (result.PlannedCanonicalizations, result.PlannedMerges, result.PlannedNoteDeletions));
        Assert.Equal((0, 0, 0), (result.Canonicalized, result.MergedVersions, result.DeletedNotes));
        Assert.NotEmpty(result.Details);
        Assert.False(summary.HasProblems);
    }

    [Fact]
    public async Task RunAsync_FailureInOneGroup_DoesNotStopTheOthers()
    {
        TechnicalNote a = _repository.AddNote("NFE", "2026.001");
        _repository.AddVersion(a, "1.00", analysed: true);
        NoteVersion failing = _repository.AddVersion(a, "1.0");
        TechnicalNote b = _repository.AddNote("NFE", "2026.002");
        NoteVersion keeperB = _repository.AddVersion(b, "2.00", analysed: true);
        NoteVersion dupB = _repository.AddVersion(b, "2.0");
        _repository.FailForVersions.Add(failing.Id);

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: false);

        Assert.Contains(failing, _repository.Versions);
        Assert.DoesNotContain(dupB, _repository.Versions);
        Assert.Contains(keeperB, _repository.Versions);
        CategoryMergeResult result = Assert.Single(summary.Categories);
        Assert.Equal((1, 1), (result.Failed, result.MergedVersions));
        Assert.True(summary.HasProblems);
    }

    private Milestone AddManualWithExcerpt(NoteVersion version, DateOnly date, MilestoneType type, string? excerpt)
    {
        Milestone milestone = Milestone.Create(version.Id, date, type, "Marco", excerpt);
        milestone.Correct(date, type, "Corrigido");
        _repository.Milestones.Add(milestone);
        return milestone;
    }

    [Fact]
    public async Task RunAsync_ManualMove_WithForce_RemovesKeeperAiTwinBySourceExcerpt()
    {
        TechnicalNote note = _repository.AddNote("NFE", "2026.001");
        NoteVersion keeper = _repository.AddVersion(note, "1.00", analysed: true);
        NoteVersion dup = _repository.AddVersion(note, "1.0");
        Milestone twin = Milestone.Create(keeper.Id, new DateOnly(2027, 1, 1), MilestoneType.Production, "IA", "Produção  em janeiro");
        Milestone other = Milestone.Create(keeper.Id, new DateOnly(2027, 5, 1), MilestoneType.Production, "IA", "Outro trecho");
        _repository.Milestones.Add(twin);
        _repository.Milestones.Add(other);
        Milestone corrected = AddManualWithExcerpt(dup, new DateOnly(2027, 3, 1), MilestoneType.Production, "producao em janeiro");

        await CreateService().RunAsync(dryRun: false, new DuplicateNotesMergeOptions(Force: true));

        Assert.DoesNotContain(twin, _repository.Milestones);
        Assert.Contains(other, _repository.Milestones);
        Assert.Equal(keeper.Id, corrected.NoteVersionId);
        IReadOnlyList<Milestone> timeline = MilestoneTimeline.Effective(_repository.Versions, _repository.Milestones);
        Assert.DoesNotContain(timeline, m => m.Date == new DateOnly(2027, 1, 1));
        Assert.Contains(timeline, m => m.Date == new DateOnly(2027, 3, 1));
    }

    [Fact]
    public async Task RunAsync_ManualMove_WithForce_RemovesTheOnlyKeeperMilestoneOfTheSameType()
    {
        TechnicalNote note = _repository.AddNote("NFE", "2026.001");
        NoteVersion keeper = _repository.AddVersion(note, "1.00", analysed: true);
        NoteVersion dup = _repository.AddVersion(note, "1.0");
        Milestone twin = Milestone.Create(keeper.Id, new DateOnly(2027, 1, 1), MilestoneType.Production, "IA", null);
        Milestone mandatory = Milestone.Create(keeper.Id, new DateOnly(2027, 6, 1), MilestoneType.Mandatory, "IA", null);
        _repository.Milestones.Add(twin);
        _repository.Milestones.Add(mandatory);
        Milestone corrected = AddManualWithExcerpt(dup, new DateOnly(2027, 3, 1), MilestoneType.Production, null);

        await CreateService().RunAsync(dryRun: false, new DuplicateNotesMergeOptions(Force: true));

        IReadOnlyList<Milestone> timeline = MilestoneTimeline.Effective(_repository.Versions, _repository.Milestones);
        Assert.Equal([new DateOnly(2027, 3, 1), new DateOnly(2027, 6, 1)], timeline.Select(m => m.Date).ToArray());
        Assert.Contains(corrected, timeline);
    }

    [Fact]
    public async Task RunAsync_ManualMove_TwoAiMilestonesOfTheTypeAndNoExcerptMatch_SkipsGroupAndReports()
    {
        TechnicalNote note = _repository.AddNote("NFE", "2026.001");
        NoteVersion keeper = _repository.AddVersion(note, "1.00", analysed: true);
        NoteVersion dup = _repository.AddVersion(note, "1.0");
        Milestone a = Milestone.Create(keeper.Id, new DateOnly(2027, 1, 1), MilestoneType.Production, "IA", "trecho a");
        Milestone b = Milestone.Create(keeper.Id, new DateOnly(2027, 2, 1), MilestoneType.Production, "IA", "trecho b");
        _repository.Milestones.Add(a);
        _repository.Milestones.Add(b);
        Milestone corrected = AddManualWithExcerpt(dup, new DateOnly(2027, 3, 1), MilestoneType.Production, "trecho c");

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: false, new DuplicateNotesMergeOptions(Force: true));

        Assert.Equal(2, _repository.Versions.Count);
        Assert.Equal(3, _repository.Milestones.Count);
        Assert.Equal(dup.Id, corrected.NoteVersionId);
        Assert.Equal(0, _repository.SaveCount);
        CategoryMergeResult result = Assert.Single(summary.Categories);
        Assert.Contains("não foi possível identificar o marco que a correção", Assert.Single(result.SkippedMerges));
        Assert.True(summary.HasProblems);
    }

    [Fact]
    public async Task RunAsync_ManualMove_KeeperHasSameTypeAndDate_ReceivesTheCorrectedDescription()
    {
        TechnicalNote note = _repository.AddNote("NFE", "2026.001");
        NoteVersion keeper = _repository.AddVersion(note, "1.00", analysed: true);
        NoteVersion dup = _repository.AddVersion(note, "1.0");
        DateOnly date = new(2027, 1, 1);
        Milestone kept = Milestone.Create(keeper.Id, date, MilestoneType.Production, "Descrição da IA", "trecho");
        _repository.Milestones.Add(kept);
        Milestone corrected = Milestone.Create(dup.Id, date, MilestoneType.Production, "x", "trecho");
        corrected.Correct(date, MilestoneType.Production, "Descrição corrigida");
        _repository.Milestones.Add(corrected);

        await CreateService().RunAsync(dryRun: false, new DuplicateNotesMergeOptions(Force: true));

        Assert.Same(kept, Assert.Single(_repository.Milestones));
        Assert.Equal("Descrição corrigida", kept.Description);
        Assert.True(kept.IsManuallyCorrected);
        Assert.Equal(date, kept.Date);
    }

    [Fact]
    public async Task RunAsync_ManualMove_KeeperHasManualOfSameTypeAndOtherDate_SkipsGroupEvenWithForce()
    {
        TechnicalNote note = _repository.AddNote("NFE", "2026.001");
        NoteVersion keeper = _repository.AddVersion(note, "1.00", analysed: true);
        NoteVersion dup = _repository.AddVersion(note, "1.0");
        Milestone keeperManual = AddManualWithExcerpt(keeper, new DateOnly(2027, 1, 1), MilestoneType.Production, null);
        Milestone dupManual = AddManualWithExcerpt(dup, new DateOnly(2027, 3, 1), MilestoneType.Production, null);

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: false, new DuplicateNotesMergeOptions(Force: true));

        Assert.Equal(2, _repository.Versions.Count);
        Assert.Equal(0, _repository.SaveCount);
        Assert.Equal(keeper.Id, keeperManual.NoteVersionId);
        Assert.Equal(dup.Id, dupManual.NoteVersionId);
        CategoryMergeResult result = Assert.Single(summary.Categories);
        Assert.Contains("marco manual", Assert.Single(result.SkippedMerges));
        Assert.Equal(0, result.MergedVersions);
        Assert.True(summary.HasProblems);
    }

    [Fact]
    public async Task RunAsync_GroupSkippedWithoutForce_DoesNotStopAnotherGroup()
    {
        TechnicalNote a = _repository.AddNote("NFE", "2026.001");
        _repository.AddVersion(a, "1.00", analysed: true);
        NoteVersion blockedDup = _repository.AddVersion(a, "1.0");
        _repository.AddManualMilestone(blockedDup, new DateOnly(2027, 1, 1), MilestoneType.Production);
        TechnicalNote b = _repository.AddNote("NFE", "2026.002");
        _repository.AddVersion(b, "2.00", analysed: true);
        NoteVersion freeDup = _repository.AddVersion(b, "2.0");

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: false);

        Assert.Contains(blockedDup, _repository.Versions);
        Assert.DoesNotContain(freeDup, _repository.Versions);
        CategoryMergeResult result = Assert.Single(summary.Categories);
        Assert.Single(result.SkippedMerges);
        Assert.Equal(1, result.MergedVersions);
    }

    [Fact]
    public async Task RunAsync_TransitiveChainAcrossTwoNotes_CollapsesIntoOneVersion()
    {
        TechnicalNote noteA = _repository.AddNote("NFE", "2026.001");
        NoteVersion a1 = _repository.AddVersion(noteA, "1.0", HashX);
        NoteVersion a2 = _repository.AddVersion(noteA, "1.00", analysed: true);
        TechnicalNote noteB = _repository.AddNote("NFE", "2026.002");
        NoteVersion b1 = _repository.AddVersion(noteB, "1.00", HashX);

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: false);

        Assert.Same(a2, Assert.Single(_repository.Versions));
        Assert.DoesNotContain(a1, _repository.Versions);
        Assert.DoesNotContain(b1, _repository.Versions);
        Assert.DoesNotContain(noteB, _repository.Notes);
        Assert.Contains(noteA, _repository.Notes);
        Assert.Equal((2, 1), (summary.TotalMergedVersions, summary.TotalDeletedNotes));
    }

    [Fact]
    public async Task RunAsync_MaxMergesZero_SkipsCategoryWithMerges_ButNotOneWithCanonicalizationOnly()
    {
        TechnicalNote note = _repository.AddNote("NFE", "2026.001");
        _repository.AddVersion(note, "1.0", milestones: 1);
        _repository.AddVersion(note, "1.00");
        TechnicalNote lone = _repository.AddNote("CTE", "2026.001");
        NoteVersion nonCanonical = _repository.AddVersion(lone, "v2.0");

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: false, new DuplicateNotesMergeOptions(MaxMerges: 0));

        Assert.Equal(3, _repository.Versions.Count);
        Assert.Equal("2.00", nonCanonical.Version);
        CategoryMergeResult nfe = Assert.Single(summary.Categories, c => c.CategoryCode == "NFE");
        Assert.True(nfe.Skipped);
        CategoryMergeResult cte = Assert.Single(summary.Categories, c => c.CategoryCode == "CTE");
        Assert.False(cte.Skipped);
        Assert.Equal(1, cte.Canonicalized);
    }

    [Fact]
    public async Task RunAsync_AmbiguousVersions_AreGroupedByTheirCanonicalForm_AndNeverCollideWithOthers()
    {
        TechnicalNote note = _repository.AddNote("NFE", "2026.001");
        NoteVersion same = _repository.AddVersion(note, "1.1", analysed: true);
        NoteVersion alias = _repository.AddVersion(note, "v1.1");
        NoteVersion tens = _repository.AddVersion(note, "1.10");
        NoteVersion units = _repository.AddVersion(note, "1.01");

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: false);

        Assert.DoesNotContain(alias, _repository.Versions);
        Assert.Contains(same, _repository.Versions);
        Assert.Contains(tens, _repository.Versions);
        Assert.Contains(units, _repository.Versions);
        Assert.Equal(1, summary.TotalMergedVersions);
        Assert.False(summary.HasProblems);
    }

    [Fact]
    public async Task RunAsync_Fake_RefusesTwoEqualVersionsOnTheSameNote()
    {
        TechnicalNote note = _repository.AddNote("NFE", "2026.001");
        _repository.AddVersion(note, "1.00");
        _repository.AddVersion(note, "1.00");

        await Assert.ThrowsAsync<InvalidOperationException>(() => _repository.SaveChangesAsync());
    }

    [Fact]
    public async Task RunAsync_Describe_ShowsHashPrefixesWhenPdfsDiffer()
    {
        TechnicalNote note = _repository.AddNote("NFE", "2026.001");
        _repository.AddVersion(note, "1.00", HashX, analysed: true);
        _repository.AddVersion(note, "1.0", HashY);

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: true);

        string line = Assert.Single(Assert.Single(summary.Categories).Details, d => d.Contains("manter"));
        Assert.Contains("PDFs diferentes", line);
        Assert.Contains("aaaaaaaa", line);
        Assert.Contains("bbbbbbbb", line);
        Assert.DoesNotContain(new string('a', 20), line);
    }

    [Fact]
    public async Task RunAsync_Describe_SameHash_DoesNotMentionDifferentPdfs()
    {
        TechnicalNote note = _repository.AddNote("NFE", "2026.001");
        _repository.AddVersion(note, "1.00", HashX, analysed: true);
        _repository.AddVersion(note, "1.0", HashX);

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: true);

        string line = Assert.Single(Assert.Single(summary.Categories).Details, d => d.Contains("manter"));
        Assert.DoesNotContain("PDFs diferentes", line);
    }

    [Fact]
    public async Task RunAsync_Describe_CrossNoteShowsSurvivingNoteAndNullVersionAsSemVersao()
    {
        TechnicalNote keeperNote = _repository.AddNote("NFE", "2026.001");
        _repository.AddVersion(keeperNote, null, HashX, analysed: true);
        TechnicalNote dupNote = _repository.AddNote("NFE", "2026.002");
        _repository.AddVersion(dupNote, null, HashX);

        DuplicateNotesMergeSummary summary = await CreateService().RunAsync(dryRun: true);

        string line = Assert.Single(Assert.Single(summary.Categories).Details, d => d.Contains("manter"));
        Assert.Contains("sem versão", line);
        Assert.Contains("permanece a NT 2026.001", line);
        Assert.DoesNotContain("vnull", line);
    }
}
