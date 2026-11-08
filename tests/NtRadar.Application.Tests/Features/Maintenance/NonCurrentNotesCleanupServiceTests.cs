using Microsoft.Extensions.Logging.Abstractions;
using NtRadar.Application.Features.Collection;
using NtRadar.Application.Features.Maintenance;
using NtRadar.Application.Tests.Fakes;

namespace NtRadar.Application.Tests.Features.Maintenance;

public sealed class NonCurrentNotesCleanupServiceTests
{
    private readonly FakeNoteCleanupRepository _repository = new();

    private NonCurrentNotesCleanupService CreateService(params FakeScraper[] scrapers)
    {
        return new NonCurrentNotesCleanupService(scrapers, _repository, _repository, NullLogger<NonCurrentNotesCleanupService>.Instance);
    }

    private static CollectedPublication Pub(string number, string category = "NFE")
    {
        return new CollectedPublication(number, "1.00", new DateOnly(2026, 1, 1), new Uri("https://example.com/nt.pdf"), category, "NT " + number);
    }

    [Fact]
    public async Task RunAsync_DeletesOnlyNotesMissingFromTheCurrentList()
    {
        _repository.AddNote("NFE", "2026.001");
        _repository.AddNote("NFE", "2020.001");
        _repository.AddNote("NFE", "2019.002");
        FakeScraper scraper = FakeScraper.Returning("nfe", Pub("2026.001"));

        NonCurrentNotesCleanupSummary summary = await CreateService(scraper).RunAsync(dryRun: false);

        Assert.Equal(["2019.002", "2020.001"], _repository.DeletedNumbers.Order());
        CategoryCleanupResult result = Assert.Single(summary.Categories);
        Assert.Equal(("NFE", 1, 2, 2, 0, null), (result.CategoryCode, result.CurrentCount, result.Candidates.Count, result.Deleted, result.Failed, result.SkippedReason));
        Assert.Equal(2, summary.TotalDeleted);
    }

    [Fact]
    public async Task RunAsync_PreservesDevelopmentExamples()
    {
        _repository.AddNote("NFE", "EX 2026.001");
        _repository.AddNote("NFE", "ex 2026.002");
        _repository.AddNote("NFE", "2020.001");
        FakeScraper scraper = FakeScraper.Returning("nfe", Pub("2026.001"));

        await CreateService(scraper).RunAsync(dryRun: false);

        Assert.Equal(["2020.001"], _repository.DeletedNumbers);
    }

    [Fact]
    public async Task RunAsync_CurrentNumberMatchIsCaseInsensitive()
    {
        _repository.AddNote("NFE", "NTC 2025.001");
        FakeScraper scraper = FakeScraper.Returning("nfe", Pub("ntc 2025.001"));

        await CreateService(scraper).RunAsync(dryRun: false);

        Assert.Empty(_repository.DeletedNumbers);
    }

    [Fact]
    public async Task RunAsync_ScraperFails_SkipsCategoryAndDeletesNothing()
    {
        _repository.AddNote("NFE", "2020.001");
        FakeScraper scraper = FakeScraper.Throwing("nfe", new InvalidDataException("layout"));

        NonCurrentNotesCleanupSummary summary = await CreateService(scraper).RunAsync(dryRun: false);

        Assert.Empty(_repository.DeletedNumbers);
        Assert.Empty(_repository.Operations);
        CategoryCleanupResult result = Assert.Single(summary.Categories);
        Assert.True(result.Skipped);
        Assert.Contains("layout", result.SkippedReason);
    }

    [Fact]
    public async Task RunAsync_EmptyListing_SkipsCategoryAndDeletesNothing()
    {
        _repository.AddNote("NFE", "2020.001");
        FakeScraper scraper = FakeScraper.Returning("nfe");

        NonCurrentNotesCleanupSummary summary = await CreateService(scraper).RunAsync(dryRun: false);

        Assert.Empty(_repository.Operations);
        Assert.Equal("listagem vazia", Assert.Single(summary.Categories).SkippedReason);
    }

    [Fact]
    public async Task RunAsync_FailedScraperDoesNotBlockOtherCategories()
    {
        _repository.AddNote("NFE", "2020.001");
        _repository.AddNote("CTE", "2019.001");
        FakeScraper failing = FakeScraper.Throwing("nfe", new HttpRequestException("fora do ar"));
        FakeScraper ok = new("cte", _ => Task.FromResult<IReadOnlyList<CollectedPublication>>([Pub("2026.001", "CTE")]), "CTE");

        NonCurrentNotesCleanupSummary summary = await CreateService(failing, ok).RunAsync(dryRun: false);

        Assert.Equal(["2019.001"], _repository.DeletedNumbers);
        Assert.True(summary.Categories[0].Skipped);
        Assert.False(summary.Categories[1].Skipped);
    }

    [Fact]
    public async Task RunAsync_DryRun_ReportsCandidatesButDeletesNothing()
    {
        _repository.AddNote("NFE", "2020.001");
        _repository.AddNote("NFE", "2026.001");
        FakeScraper scraper = FakeScraper.Returning("nfe", Pub("2026.001"));

        NonCurrentNotesCleanupSummary summary = await CreateService(scraper).RunAsync(dryRun: true);

        Assert.Empty(_repository.Operations);
        Assert.True(summary.DryRun);
        CategoryCleanupResult result = Assert.Single(summary.Categories);
        Assert.Equal(["2020.001"], result.Candidates);
        Assert.Equal(0, result.Deleted);
    }

    [Fact]
    public async Task RunAsync_DeletesInForeignKeySafeOrderWithOneSavePerNote()
    {
        _repository.AddNote("NFE", "2020.001", versions: 2, trackings: 1, annotations: 1);
        _repository.AddNote("NFE", "2019.001", versions: 1, trackings: 0, annotations: 0);
        FakeScraper scraper = FakeScraper.Returning("nfe", Pub("2026.001"));

        await CreateService(scraper).RunAsync(false, new NonCurrentNotesCleanupOptions(Force: true));

        // Ordenado por número: 2019.001 primeiro
        Assert.Equal(
            [
                "Milestone", "Analysis", "Version", "Note:2019.001", "Save",
                "Annotation", "Tracking", "Milestone", "Milestone", "Analysis", "Analysis", "Version", "Version", "Note:2020.001", "Save",
            ],
            _repository.Operations);
    }

    [Fact]
    public async Task RunAsync_FailureOnOneNote_ContinuesWithTheOthersAndCountsFailure()
    {
        _repository.AddNote("NFE", "2019.001");
        _repository.AddNote("NFE", "2020.001");
        _repository.FailSaveFor.Add("2019.001");
        FakeScraper scraper = FakeScraper.Returning("nfe", Pub("2026.001"));

        NonCurrentNotesCleanupSummary summary = await CreateService(scraper).RunAsync(dryRun: false);

        Assert.Equal(["2020.001"], _repository.DeletedNumbers);
        CategoryCleanupResult result = Assert.Single(summary.Categories);
        Assert.Equal((1, 1), (result.Deleted, result.Failed));
    }

    [Fact]
    public async Task RunAsync_PartialListing_SkipsCategoryAndDeletesNothing()
    {
        _repository.AddNote("NFE", "2026.002");
        _repository.AddNote("NFE", "2020.001");
        FakeScraper scraper = new("nfe", _ => Task.FromResult<IReadOnlyList<CollectedPublication>>([Pub("2026.001")])) { Skipped = 1 };

        NonCurrentNotesCleanupSummary summary = await CreateService(scraper).RunAsync(dryRun: false);

        Assert.Empty(_repository.Operations);
        CategoryCleanupResult result = Assert.Single(summary.Categories);
        Assert.Equal("listagem parcial: 1 itens não interpretados", result.SkippedReason);
        Assert.Equal(0, result.Deleted);
    }

    [Fact]
    public async Task RunAsync_MoreCandidatesThanLimit_SkipsCategory()
    {
        for (int i = 0; i < 3; i++)
        {
            _repository.AddNote("NFE", $"2019.00{i}");
        }

        NonCurrentNotesCleanupSummary summary = await CreateService(FakeScraper.Returning("nfe", Pub("2026.001")))
            .RunAsync(false, new NonCurrentNotesCleanupOptions(MaxDeletions: 2));

        Assert.Empty(_repository.Operations);
        CategoryCleanupResult result = Assert.Single(summary.Categories);
        Assert.True(result.Skipped);
        Assert.Contains("3", result.SkippedReason);
        Assert.Contains("limite", result.SkippedReason);
        Assert.Equal(3, result.Candidates.Count);
    }

    [Fact]
    public async Task RunAsync_CandidatesAtTheLimit_AreDeleted()
    {
        _repository.AddNote("NFE", "2019.001");
        _repository.AddNote("NFE", "2019.002");

        await CreateService(FakeScraper.Returning("nfe", Pub("2026.001")))
            .RunAsync(false, new NonCurrentNotesCleanupOptions(MaxDeletions: 2));

        Assert.Equal(2, _repository.DeletedNumbers.Count);
    }

    [Fact]
    public async Task RunAsync_DefaultLimitIsTwenty()
    {
        for (int i = 0; i < 21; i++)
        {
            _repository.AddNote("NFE", $"2019.{i:000}");
        }

        NonCurrentNotesCleanupSummary summary = await CreateService(FakeScraper.Returning("nfe", Pub("2026.001"))).RunAsync(false);

        Assert.Empty(_repository.Operations);
        Assert.True(Assert.Single(summary.Categories).Skipped);
    }

    [Fact]
    public async Task RunAsync_CandidateWithUserData_IsSkippedWithoutForce()
    {
        _repository.AddNote("NFE", "2019.001");
        _repository.AddNote("NFE", "2020.001", trackings: 1, annotations: 2);

        NonCurrentNotesCleanupSummary summary = await CreateService(FakeScraper.Returning("nfe", Pub("2026.001"))).RunAsync(false);

        Assert.Empty(_repository.Operations);
        CategoryCleanupResult result = Assert.Single(summary.Categories);
        Assert.True(result.Skipped);
        Assert.Contains("2020.001", result.SkippedReason);
        Assert.Contains("--force", result.SkippedReason);
    }

    [Fact]
    public async Task RunAsync_CandidateWithUserData_IsDeletedWithForce()
    {
        _repository.AddNote("NFE", "2020.001", trackings: 1, annotations: 2);

        NonCurrentNotesCleanupSummary summary = await CreateService(FakeScraper.Returning("nfe", Pub("2026.001")))
            .RunAsync(false, new NonCurrentNotesCleanupOptions(Force: true));

        Assert.Equal(["2020.001"], _repository.DeletedNumbers);
        Assert.False(Assert.Single(summary.Categories).Skipped);
    }

    [Fact]
    public async Task RunAsync_ForceDoesNotBypassPartialListing()
    {
        _repository.AddNote("NFE", "2020.001");
        FakeScraper partial = new("nfe", _ => Task.FromResult<IReadOnlyList<CollectedPublication>>([Pub("2026.001")])) { Skipped = 2 };

        await CreateService(partial).RunAsync(false, new NonCurrentNotesCleanupOptions(Force: true));

        Assert.Empty(_repository.Operations);
    }

    [Fact]
    public async Task RunAsync_DryRunWithUserData_ReportsSkip()
    {
        _repository.AddNote("NFE", "2020.001", trackings: 1, annotations: 0);

        NonCurrentNotesCleanupSummary summary = await CreateService(FakeScraper.Returning("nfe", Pub("2026.001"))).RunAsync(dryRun: true);

        Assert.True(Assert.Single(summary.Categories).Skipped);
    }

    [Fact]
    public void Summary_HasProblems_WhenSkippedOrFailed()
    {
        CategoryCleanupResult ok = new("NFE", "s", 1, [], 0, 0, null);
        Assert.False(new NonCurrentNotesCleanupSummary(false, [ok]).HasProblems);
        Assert.True(new NonCurrentNotesCleanupSummary(false, [ok, new("CTE", "s", 0, [], 0, 0, "x")]).HasProblems);
        Assert.True(new NonCurrentNotesCleanupSummary(false, [new("NFE", "s", 1, ["a"], 0, 1, null)]).HasProblems);
    }

    [Fact]
    public async Task RunAsync_UserDataAppearsAfterListing_SkipsTheNoteWithoutForce()
    {
        _repository.AddNote("NFE", "2020.001", trackings: 1, annotations: 1);
        _repository.AddNote("NFE", "2019.001");
        _repository.StaleListing = true;

        NonCurrentNotesCleanupSummary summary = await CreateService(FakeScraper.Returning("nfe", Pub("2026.001"))).RunAsync(false);

        Assert.Equal(["2019.001"], _repository.DeletedNumbers);
        CategoryCleanupResult result = Assert.Single(summary.Categories);
        Assert.Equal(1, result.Deleted);
        string skipped = Assert.Single(result.SkippedNotes);
        Assert.Contains("2020.001", skipped);
        Assert.Contains("dados de usuários", skipped);
        Assert.True(summary.HasProblems);
    }

    [Fact]
    public async Task RunAsync_UserDataAppearsAfterListing_IsDeletedWithForce()
    {
        _repository.AddNote("NFE", "2020.001", trackings: 1, annotations: 1);
        _repository.StaleListing = true;

        await CreateService(FakeScraper.Returning("nfe", Pub("2026.001"))).RunAsync(false, new NonCurrentNotesCleanupOptions(Force: true));

        Assert.Equal(["2020.001"], _repository.DeletedNumbers);
    }

    [Fact]
    public async Task RunAsync_CallerCancellation_Propagates()
    {
        using CancellationTokenSource cts = new();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateService(FakeScraper.Returning("nfe", Pub("2026.001"))).RunAsync(false, null, cts.Token));
    }
}
