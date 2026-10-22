using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NtRadar.Application.Common;
using NtRadar.Domain.Entities;
using NtRadar.Infrastructure.Persistence;
using NtRadar.Infrastructure.Persistence.Repositories;

namespace NtRadar.Infrastructure.Tests.Persistence.Repositories;

// UnitOfWork no Blazor Server (T-106): o DbContext scoped vive o circuito inteiro, então uma gravação que falha
// não pode deixar entidades rastreadas para a próxima gravação (sem relação) do mesmo circuito tentar de novo
public sealed class UnitOfWorkTests : IDisposable
{
    private readonly DbContextOptions<NtRadarDbContext> _options;
    private readonly FailingSaveInterceptor _interceptor = new();
    private readonly NtRadarDbContext _context;

    public UnitOfWorkTests()
    {
        string database = $"ntradar-uow-{Guid.NewGuid()}";

        _options = new DbContextOptionsBuilder<NtRadarDbContext>()
            .UseInMemoryDatabase(database)
            .Options;

        _context = new NtRadarDbContext(new DbContextOptionsBuilder<NtRadarDbContext>()
            .UseInMemoryDatabase(database)
            .AddInterceptors(_interceptor)
            .Options);

        _context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    [Fact]
    public async Task SaveChangesAsync_Failure_ClearsTrackerAndRethrowsSameException()
    {
        DbUpdateException failure = new("generic failure");
        _interceptor.FailNextWith(failure);
        new CategoryRepository(_context).Add(Category.Create("BPE", "BP-e"));

        DbUpdateException thrown = await Assert.ThrowsAsync<DbUpdateException>(() => new UnitOfWork(_context).SaveChangesAsync());

        Assert.Same(failure, thrown);
        Assert.Empty(_context.ChangeTracker.Entries());
    }

    [Fact]
    public async Task SaveChangesAsync_UniqueViolation_ThrowsConflictWithFriendlyMessageAndClearsTracker()
    {
        DbUpdateException failure = UniqueViolationTranslatorTests.UniqueViolation("ix_technical_note_category_id_number");
        _interceptor.FailNextWith(failure);
        new CategoryRepository(_context).Add(Category.Create("BPE", "BP-e"));

        ConflictException conflict = await Assert.ThrowsAsync<ConflictException>(() => new UnitOfWork(_context).SaveChangesAsync());

        Assert.Equal("Já existe uma NT com este número nesta categoria.", conflict.Message);
        Assert.Equal(ConflictReason.Duplicate, conflict.Reason);
        Assert.Same(failure, conflict.InnerException);
        Assert.Empty(_context.ChangeTracker.Entries());
    }

    // T-305: o token xmin não bateu (outra operação gravou a linha depois da leitura): ConflictException de alteração
    // concorrente, com o tracker limpo como nas demais falhas
    [Fact]
    public async Task SaveChangesAsync_ConcurrencyFailure_ThrowsConcurrentChangeConflictAndClearsTracker()
    {
        DbUpdateConcurrencyException failure = new("xmin mudou");
        _interceptor.FailNextWith(failure);
        new CategoryRepository(_context).Add(Category.Create("BPE", "BP-e"));

        ConflictException conflict = await Assert.ThrowsAsync<ConflictException>(() => new UnitOfWork(_context).SaveChangesAsync());

        Assert.Equal(ConflictReason.ConcurrentChange, conflict.Reason);
        Assert.Equal("Os dados foram alterados por outra operação. Recarregue e tente de novo.", conflict.Message);
        Assert.Same(failure, conflict.InnerException);
        Assert.Empty(_context.ChangeTracker.Entries());
    }

    [Fact]
    public async Task SaveChangesAsync_AfterFailure_NextUnrelatedSaveSucceedsWithoutRetryingFailedEntity()
    {
        UnitOfWork unitOfWork = new(_context);
        CategoryRepository repository = new(_context);

        _interceptor.FailNextWith(UniqueViolationTranslatorTests.UniqueViolation("ix_category_code"));
        repository.Add(Category.Create("BPE", "BP-e"));
        await Assert.ThrowsAsync<ConflictException>(() => unitOfWork.SaveChangesAsync());

        repository.Add(Category.Create("GTVE", "GTV-e"));
        await unitOfWork.SaveChangesAsync();

        await using NtRadarDbContext other = new(_options);
        Assert.NotNull(await new CategoryRepository(other).GetByCodeAsync("GTVE"));
        Assert.Null(await new CategoryRepository(other).GetByCodeAsync("BPE"));
    }

    [Fact]
    public async Task SaveChangesAsync_Success_PersistsChanges()
    {
        new CategoryRepository(_context).Add(Category.Create("BPE", "BP-e"));

        await new UnitOfWork(_context).SaveChangesAsync();

        await using NtRadarDbContext other = new(_options);
        Assert.NotNull(await new CategoryRepository(other).GetByCodeAsync("BPE"));
    }

    // Simula a falha do banco no SaveChanges (o InMemory não aplica índices únicos)
    private sealed class FailingSaveInterceptor : SaveChangesInterceptor
    {
        private Exception? _next;

        public void FailNextWith(Exception exception) => _next = exception;

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (_next is { } failure)
            {
                _next = null;
                throw failure;
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}
