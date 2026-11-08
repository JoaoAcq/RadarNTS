using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Features.Collection;
using NtRadar.Infrastructure.Persistence;
using NtRadar.Infrastructure.Persistence.Repositories;

namespace NtRadar.Infrastructure.Tests.Persistence.Repositories;

// Execuções da coleta (T-407) sobre o InMemory: gravação pela unidade de trabalho e leitura da última execução
public sealed class CollectionRunRepositoryTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 10, 22, 12, 0, 0, TimeSpan.Zero);

    private readonly DbContextOptions<NtRadarDbContext> _options;
    private readonly NtRadarDbContext _context;

    public CollectionRunRepositoryTests()
    {
        _options = new DbContextOptionsBuilder<NtRadarDbContext>()
            .UseInMemoryDatabase($"ntradar-runs-{Guid.NewGuid()}")
            .Options;
        _context = new NtRadarDbContext(_options);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static CollectionRunRecord Run(int hoursLater, CollectionRunOutcome outcome)
    {
        return new CollectionRunRecord(Guid.CreateVersion7(), Start.AddHours(hoursLater), Start.AddHours(hoursLater).AddMinutes(1), outcome, false, 1, 0, 2, 3, 1, 0);
    }

    [Fact]
    public async Task WithoutRuns_ReturnsNull()
    {
        CollectionRunRepository repository = new(_context);

        Assert.Null(await repository.GetLatestAsync());
        Assert.Null(await repository.GetLastSucceededAtAsync());
    }

    [Fact]
    public async Task Add_IsSavedByTheUnitOfWork_AndRoundTrips()
    {
        CollectionRunRecord run = Run(0, CollectionRunOutcome.PartiallySucceeded);
        new CollectionRunRepository(_context).Add(run);

        await using (NtRadarDbContext before = new(_options))
        {
            Assert.Null(await new CollectionRunRepository(before).GetLatestAsync());
        }

        await new UnitOfWork(_context).SaveChangesAsync();

        await using NtRadarDbContext after = new(_options);
        Assert.Equal(run, await new CollectionRunRepository(after).GetLatestAsync());
    }

    [Fact]
    public async Task GetLatest_AndLastSucceeded_UseFinishedAt()
    {
        CollectionRunRecord oldSuccess = Run(0, CollectionRunOutcome.Succeeded);
        CollectionRunRecord newSuccess = Run(6, CollectionRunOutcome.Succeeded);
        CollectionRunRecord latestFailure = Run(12, CollectionRunOutcome.Failed);
        CollectionRunRepository repository = new(_context);
        repository.Add(newSuccess);
        repository.Add(latestFailure);
        repository.Add(oldSuccess);
        await new UnitOfWork(_context).SaveChangesAsync();

        await using NtRadarDbContext other = new(_options);
        CollectionRunRepository reader = new(other);

        Assert.Equal(latestFailure, await reader.GetLatestAsync());
        Assert.Equal(newSuccess.FinishedAt, await reader.GetLastSucceededAtAsync());
    }
}
