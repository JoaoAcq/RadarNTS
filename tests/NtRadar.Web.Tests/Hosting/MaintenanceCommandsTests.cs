using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NtRadar.Application.Features.Collection;
using NtRadar.Application.Features.Maintenance;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;
using NtRadar.Web.Hosting;

namespace NtRadar.Web.Tests.Hosting;

// Comando de manutenção da T-206: leitura dos argumentos e saída no console
public class MaintenanceCommandsTests
{
    [Theory]
    [InlineData("--maintenance:cleanup-non-current-notes", true)]
    [InlineData("--MAINTENANCE:CLEANUP-NON-CURRENT-NOTES", true)]
    [InlineData("--dry-run", false)]
    [InlineData("--urls", false)]
    public void IsCleanupRequested_RecognizesTheCommandArgument(string arg, bool expected)
    {
        Assert.Equal(expected, MaintenanceCommands.IsCleanupRequested(["--other", arg]));
    }

    [Fact]
    public void IsDryRun_OnlyWhenFlagIsPresent()
    {
        Assert.True(MaintenanceCommands.IsDryRun(["--maintenance:cleanup-non-current-notes", "--dry-run"]));
        Assert.False(MaintenanceCommands.IsDryRun(["--maintenance:cleanup-non-current-notes"]));
    }

    [Fact]
    public void FormatSummary_ShowsPerCategoryNumbersAndSkippedReason()
    {
        NonCurrentNotesCleanupSummary summary = new(
            DryRun: true,
            [
                new CategoryCleanupResult("NFE", "nfe-portal", 109, ["2020.001", "2019.002"], 0, 0, null),
                new CategoryCleanupResult("CTE", "cte-portal", 0, [], 0, 0, "listagem vazia"),
            ]);

        string text = MaintenanceCommands.FormatSummary(summary);

        Assert.Contains("DRY RUN", text);
        Assert.Contains("vigentes no portal: 109", text);
        Assert.Contains("candidatas a apagar: 2", text);
        Assert.Contains("2020.001", text);
        Assert.Contains("ignorada: listagem vazia", text);
        Assert.Contains("Total: 2 candidatas, 0 apagadas.", text);
    }

    private sealed class EmptyScraper : INoteSourceScraper
    {
        public string SourceName => "nfe-portal";

        public string CategoryCode => "NFE";

        public Task<IReadOnlyList<CollectedPublication>> CollectAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<CollectedPublication>>([]);
        }

        public Task<ListingCollection> CollectForMaintenanceAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(new ListingCollection([], 0, 0));
        }
    }

    private sealed class NoOpCleanup : INoteCleanupRepository, IUnitOfWork
    {
        public Task<IReadOnlyList<StoredNote>> ListNotesAsync(string categoryCode, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<StoredNote>>([]);

        public Task<NoteDeletion?> LoadForDeletionAsync(Guid technicalNoteId, CancellationToken cancellationToken = default)
            => Task.FromResult<NoteDeletion?>(null);

        public void Remove(Annotation annotation) { }

        public void Remove(Tracking tracking) { }

        public void Remove(Milestone milestone) { }

        public void Remove(Analysis analysis) { }

        public void Remove(NoteVersion version) { }

        public void Remove(TechnicalNote note) { }

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    [Fact]
    public async Task RunCleanupAsync_RunsTheServiceInAScopeAndPrintsTheSummary()
    {
        ServiceCollection services = new();
        NoOpCleanup cleanup = new();
        services.AddSingleton<INoteCleanupRepository>(cleanup);
        services.AddSingleton<IUnitOfWork>(cleanup);
        services.AddSingleton<INoteSourceScraper>(new EmptyScraper());
        services.AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(NullLogger<>));
        services.AddScoped<NonCurrentNotesCleanupService>();
        await using ServiceProvider provider = services.BuildServiceProvider();
        StringWriter output = new();

        int exitCode = await MaintenanceCommands.RunCleanupAsync(provider, dryRun: true, output);

        Assert.Equal(MaintenanceCommands.PartiallyCompleted, exitCode);
        Assert.Contains("ignorada: listagem vazia", output.ToString());
    }

    [Fact]
    public async Task RunCleanupAsync_UnexpectedFailure_PrintsMessageAndReturnsFailureCode()
    {
        await using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
        StringWriter output = new();

        int exitCode = await MaintenanceCommands.RunCleanupAsync(provider, dryRun: false, output);

        Assert.Equal(MaintenanceCommands.Failure, exitCode);
        Assert.Contains("Falha na limpeza", output.ToString());
    }

    [Theory]
    [InlineData(new string[0], 20, false)]
    [InlineData(new[] { "--force" }, 20, true)]
    [InlineData(new[] { "--max-deletions", "5" }, 5, false)]
    [InlineData(new[] { "--max-deletions=7", "--FORCE" }, 7, true)]
    public void ParseOptions_ReadsMaxDeletionsAndForce(string[] args, int maxDeletions, bool force)
    {
        NonCurrentNotesCleanupOptions options = MaintenanceCommands.ParseOptions(args);

        Assert.Equal((maxDeletions, force), (options.MaxDeletions, options.Force));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("")]
    public void ParseOptions_InvalidMaxDeletions_Throws(string value)
    {
        Assert.Throws<ArgumentException>(() => MaintenanceCommands.ParseOptions(["--max-deletions", value]));
    }

    [Fact]
    public void ParseOptions_MaxDeletionsWithoutValue_Throws()
    {
        Assert.Throws<ArgumentException>(() => MaintenanceCommands.ParseOptions(["--max-deletions"]));
    }

    [Theory]
    [InlineData(0, 0, null, MaintenanceCommands.Success)]
    [InlineData(1, 0, "listagem vazia", MaintenanceCommands.PartiallyCompleted)]
    [InlineData(1, 1, null, MaintenanceCommands.PartiallyCompleted)]
    public void ExitCodeFor_ReflectsSkippedCategoriesAndFailures(int candidates, int failed, string? skipped, int expected)
    {
        NonCurrentNotesCleanupSummary summary = new(
            false,
            [new CategoryCleanupResult("NFE", "nfe", 1, Enumerable.Repeat("x", candidates).ToList(), candidates - failed, failed, skipped)]);

        Assert.Equal(expected, MaintenanceCommands.ExitCodeFor(summary));
    }

    [Fact]
    public async Task RunCleanupAsync_SkippedCategory_ReturnsPartialCode()
    {
        ServiceProvider provider = BuildProvider(new EmptyScraper());
        await using (provider)
        {
            int exitCode = await MaintenanceCommands.RunCleanupAsync(provider, ["--dry-run"], new StringWriter());

            Assert.Equal(MaintenanceCommands.PartiallyCompleted, exitCode);
        }
    }

    [Fact]
    public async Task RunCleanupAsync_InvalidOption_ReturnsFailureCode()
    {
        ServiceProvider provider = BuildProvider(new EmptyScraper());
        await using (provider)
        {
            StringWriter output = new();

            int exitCode = await MaintenanceCommands.RunCleanupAsync(provider, ["--max-deletions", "x"], output);

            Assert.Equal(MaintenanceCommands.Failure, exitCode);
            Assert.Contains("max-deletions", output.ToString());
        }
    }

    private static ServiceProvider BuildProvider(INoteSourceScraper scraper)
    {
        ServiceCollection services = new();
        NoOpCleanup cleanup = new();
        services.AddSingleton<INoteCleanupRepository>(cleanup);
        services.AddSingleton<IUnitOfWork>(cleanup);
        services.AddSingleton(scraper);
        services.AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(NullLogger<>));
        services.AddScoped<NonCurrentNotesCleanupService>();
        return services.BuildServiceProvider();
    }

    // ---- Junção de duplicatas (T-703) ----

    [Theory]
    [InlineData("--maintenance:merge-duplicate-notes", true)]
    [InlineData("--MAINTENANCE:MERGE-DUPLICATE-NOTES", true)]
    [InlineData("--maintenance:cleanup-non-current-notes", false)]
    public void IsMergeDuplicatesRequested_RecognizesTheCommandArgument(string arg, bool expected)
    {
        Assert.Equal(expected, MaintenanceCommands.IsMergeDuplicatesRequested(["--other", arg]));
    }

    [Theory]
    [InlineData(new string[0], 20, false)]
    [InlineData(new[] { "--force" }, 20, true)]
    [InlineData(new[] { "--max-merges", "5" }, 5, false)]
    [InlineData(new[] { "--max-merges=7", "--FORCE" }, 7, true)]
    public void ParseMergeOptions_ReadsMaxMergesAndForce(string[] args, int maxMerges, bool force)
    {
        DuplicateNotesMergeOptions options = MaintenanceCommands.ParseMergeOptions(args);

        Assert.Equal((maxMerges, force), (options.MaxMerges, options.Force));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("")]
    public void ParseMergeOptions_InvalidMaxMerges_Throws(string value)
    {
        Assert.Throws<ArgumentException>(() => MaintenanceCommands.ParseMergeOptions(["--max-merges", value]));
    }

    [Fact]
    public void ParseMergeOptions_MaxMergesWithoutValue_Throws()
    {
        Assert.Throws<ArgumentException>(() => MaintenanceCommands.ParseMergeOptions(["--max-merges"]));
    }

    private static CategoryMergeResult MergeResult(int failed = 0, string? skippedReason = null, IReadOnlyList<string>? skippedMerges = null)
    {
        return new CategoryMergeResult("NFE", 2, 1, 1, 2, 1, 1, failed, skippedReason, skippedMerges ?? [], ["manter NT 2026.001 v1.00, juntar NT 2026.002 v1.00"]);
    }

    [Theory]
    [InlineData(0, null, false, MaintenanceCommands.Success)]
    [InlineData(1, null, false, MaintenanceCommands.PartiallyCompleted)]
    [InlineData(0, "limite", false, MaintenanceCommands.PartiallyCompleted)]
    [InlineData(0, null, true, MaintenanceCommands.PartiallyCompleted)]
    public void ExitCodeFor_MergeSummary_ReflectsProblems(int failed, string? skipped, bool skippedMerge, int expected)
    {
        DuplicateNotesMergeSummary summary = new(false, [MergeResult(failed, skipped, skippedMerge ? ["x"] : null)]);

        Assert.Equal(expected, MaintenanceCommands.ExitCodeFor(summary));
    }

    [Fact]
    public void FormatSummary_Merge_ShowsCountsDetailsAndSkips()
    {
        DuplicateNotesMergeSummary summary = new(true, [MergeResult(skippedMerges: ["NT 2026.002: use --force"])]);

        string text = MaintenanceCommands.FormatSummary(summary);

        Assert.Contains("DRY RUN", text);
        Assert.Contains("versões a regravar: 2", text);
        Assert.Contains("versões duplicadas a juntar: 1", text);
        Assert.Contains("NTs vazias a apagar: 1", text);
        Assert.Contains("manter NT 2026.001 v1.00", text);
        Assert.Contains("ignorada: NT 2026.002: use --force", text);
    }

    private sealed class NoOpMerge : IDuplicateNotesRepository, IUnitOfWork
    {
        public Task<IReadOnlyList<string>> ListCategoryCodesAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<string>>(["NFE"]);

        public Task<DuplicateNotesSnapshot> GetSnapshotAsync(string categoryCode, CancellationToken cancellationToken = default)
            => Task.FromResult(new DuplicateNotesSnapshot([], []));

        public Task<VersionMergeData?> LoadVersionAsync(Guid noteVersionId, CancellationToken cancellationToken = default)
            => Task.FromResult<VersionMergeData?>(null);

        public Task<NoteUserData?> LoadNoteUserDataAsync(Guid technicalNoteId, CancellationToken cancellationToken = default)
            => Task.FromResult<NoteUserData?>(null);

        public Task<int> CountOtherVersionsAsync(Guid technicalNoteId, IReadOnlyCollection<Guid> excludedVersionIds, CancellationToken cancellationToken = default)
            => Task.FromResult(0);

        public void Remove(Milestone milestone) { }

        public void Remove(Analysis analysis) { }

        public void Remove(NoteVersion version) { }

        public void Remove(Tracking tracking) { }

        public void Remove(TechnicalNote note) { }

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private static ServiceProvider BuildMergeProvider()
    {
        ServiceCollection services = new();
        NoOpMerge merge = new();
        services.AddSingleton<IDuplicateNotesRepository>(merge);
        services.AddSingleton<IUnitOfWork>(merge);
        services.AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(NullLogger<>));
        services.AddScoped<DuplicateNotesMergeService>();
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task RunMergeDuplicatesAsync_NothingToMerge_PrintsSummaryAndReturnsSuccess()
    {
        await using ServiceProvider provider = BuildMergeProvider();
        StringWriter output = new();

        int exitCode = await MaintenanceCommands.RunMergeDuplicatesAsync(provider, ["--maintenance:merge-duplicate-notes", "--dry-run"], output);

        Assert.Equal(MaintenanceCommands.Success, exitCode);
        Assert.Contains("DRY RUN", output.ToString());
        Assert.Contains("Total: 0 versões regravadas, 0 versões juntadas, 0 NTs apagadas.", output.ToString());
    }

    [Fact]
    public async Task RunMergeDuplicatesAsync_InvalidOption_ReturnsFailureCode()
    {
        await using ServiceProvider provider = BuildMergeProvider();
        StringWriter output = new();

        int exitCode = await MaintenanceCommands.RunMergeDuplicatesAsync(provider, ["--max-merges", "x"], output);

        Assert.Equal(MaintenanceCommands.Failure, exitCode);
        Assert.Contains("max-merges", output.ToString());
    }

    [Fact]
    public async Task RunMergeDuplicatesAsync_UnexpectedFailure_ReturnsFailureCode()
    {
        await using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
        StringWriter output = new();

        int exitCode = await MaintenanceCommands.RunMergeDuplicatesAsync(provider, [], output);

        Assert.Equal(MaintenanceCommands.Failure, exitCode);
        Assert.Contains("Falha na junção", output.ToString());
    }
}
