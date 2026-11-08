using NtRadar.Application.Features.Collection;
using NtRadar.Application.Tests.Fakes;

namespace NtRadar.Application.Tests.Features.Collection;

// Situação da coleta (T-407): resultado de cada execução a partir do resumo, gravação pelo Worker e leitura da última
public sealed class CollectionStatusServiceTests
{
    private static readonly DateTimeOffset Started = new(2026, 10, 22, 9, 0, 0, TimeSpan.FromHours(-3));
    private static readonly DateTimeOffset Finished = Started.AddMinutes(2);

    private readonly FakeCollectionRunRepository _runs = new();

    private CollectionStatusService CreateService() => new(_runs, _runs);

    private static SourceCollectionResult Source(string name, string? error = null, int newNotes = 0, int newVersions = 0, int revised = 0, int failures = 0)
    {
        return new SourceCollectionResult(name, 5, newNotes, newVersions, revised, 0, 0, 0, 0, failures, error);
    }

    [Fact]
    public void FromSummary_AllSourcesSucceeded_SumsTheCounts()
    {
        CollectionSummary summary = new([Source("nfe", newNotes: 1, newVersions: 2, revised: 1, failures: 1), Source("cte", newVersions: 1)]);

        CollectionRunRecord run = CollectionRunRecord.FromSummary(Started, Finished, fullSweep: true, summary);

        Assert.Equal(CollectionRunOutcome.Succeeded, run.Outcome);
        Assert.Equal(Started.ToUniversalTime(), run.StartedAt);
        Assert.Equal(TimeSpan.Zero, run.StartedAt.Offset);
        Assert.Equal(TimeSpan.Zero, run.FinishedAt.Offset);
        Assert.True(run.FullSweep);
        Assert.Equal((2, 0, 1, 3, 1, 1), (run.Sources, run.FailedSources, run.NewNotes, run.NewVersions, run.Revised, run.Failures));
        Assert.NotEqual(Guid.Empty, run.Id);
    }

    [Fact]
    public void FromSummary_SomeSourcesFailed_IsPartial_AndAllFailed_IsFailed()
    {
        CollectionRunRecord partial = CollectionRunRecord.FromSummary(Started, Finished, false, new([Source("nfe"), Source("cte", "fora do ar")]));
        CollectionRunRecord failed = CollectionRunRecord.FromSummary(Started, Finished, false, new([Source("nfe", "fora do ar")]));

        Assert.Equal(CollectionRunOutcome.PartiallySucceeded, partial.Outcome);
        Assert.Equal(1, partial.FailedSources);
        Assert.Equal(CollectionRunOutcome.Failed, failed.Outcome);
    }

    [Fact]
    public void FromFailure_IsFailedWithoutCounts()
    {
        CollectionRunRecord run = CollectionRunRecord.FromFailure(Started, Finished, fullSweep: false);

        Assert.Equal(CollectionRunOutcome.Failed, run.Outcome);
        Assert.Equal(0, run.Sources);
        Assert.Equal(Finished.ToUniversalTime(), run.FinishedAt);
    }

    [Fact]
    public async Task GetStatus_WithoutRuns_IsEmpty()
    {
        CollectionStatusDto status = await CreateService().GetCollectionStatusAsync();

        Assert.Null(status.LastRun);
        Assert.Null(status.LastSucceededAt);
    }

    [Fact]
    public async Task RecordRun_SavesTheRun_AndStatusShowsTheLatestAndTheLastSuccess()
    {
        CollectionStatusService service = CreateService();
        CollectionRunRecord succeeded = CollectionRunRecord.FromSummary(Started, Finished, false, new([Source("nfe")]));
        CollectionRunRecord failed = CollectionRunRecord.FromFailure(Started.AddHours(6), Finished.AddHours(6), false);

        await service.RecordRunAsync(succeeded);
        await service.RecordRunAsync(failed);

        Assert.Equal(2, _runs.SaveCount);
        CollectionStatusDto status = await service.GetCollectionStatusAsync();
        Assert.Equal(failed, status.LastRun);
        Assert.Equal(succeeded.FinishedAt, status.LastSucceededAt);
    }

    [Fact]
    public async Task RecordRun_RejectsNull()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => CreateService().RecordRunAsync(null!));
    }
}
