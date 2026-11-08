using Microsoft.EntityFrameworkCore;
using NtRadar.Domain.Entities;
using NtRadar.Infrastructure.Persistence;
using NtRadar.Infrastructure.Persistence.Repositories;

namespace NtRadar.Infrastructure.Tests.Persistence.Repositories;

// Isolamento de GetAnnotationAsync (T-502): a anotação só é encontrada pelo dono do acompanhamento.
// Provedor InMemory: confere o comportamento de consulta e de remoção rastreada
public sealed class TrackingRepositoryAnnotationTests : IDisposable
{
    private readonly NtRadarDbContext _context;

    private readonly TrackingRepository _repository;

    public TrackingRepositoryAnnotationTests()
    {
        _context = new NtRadarDbContext(new DbContextOptionsBuilder<NtRadarDbContext>()
            .UseInMemoryDatabase($"ntradar-trackingannotation-{Guid.NewGuid()}")
            .Options);
        _context.Database.EnsureCreated();
        _repository = new TrackingRepository(_context);
    }

    public void Dispose() => _context.Dispose();

    private async Task<(Guid UserId, Annotation Annotation)> SeedAsync()
    {
        Guid userId = Guid.NewGuid();
        Category category = _context.Categories.First();
        TechnicalNote note = TechnicalNote.Create("2026.001", "NT", category.Id);
        _context.Add(note);
        Tracking tracking = Tracking.Create(userId, note.Id);
        _context.Add(tracking);
        Annotation annotation = Annotation.Create(tracking.Id, "texto", DateTimeOffset.UtcNow);
        _context.Add(annotation);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
        return (userId, annotation);
    }

    [Fact]
    public async Task GetAnnotationAsync_OtherUser_ReturnsNull()
    {
        (_, Annotation annotation) = await SeedAsync();

        Annotation? found = await _repository.GetAnnotationAsync(Guid.NewGuid(), annotation.Id);

        Assert.Null(found);
    }

    [Fact]
    public async Task GetAnnotationAsync_Owner_ReturnsTrackedAnnotation_AndRemoveDeletesOnSave()
    {
        (Guid userId, Annotation annotation) = await SeedAsync();

        Annotation? found = await _repository.GetAnnotationAsync(userId, annotation.Id);

        Assert.NotNull(found);
        Assert.Equal(EntityState.Unchanged, _context.Entry(found).State);

        _repository.RemoveAnnotation(found);
        await _context.SaveChangesAsync();

        Assert.False(await _context.Annotations.AnyAsync(a => a.Id == annotation.Id));
    }
}
