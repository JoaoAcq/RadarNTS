using Microsoft.EntityFrameworkCore;
using NtRadar.Domain.Entities;
using NtRadar.Infrastructure.Persistence;
using NtRadar.Infrastructure.Persistence.Repositories;

namespace NtRadar.Infrastructure.Tests.Persistence.Repositories;

// Categorias acompanhadas (T-503) sobre o provedor InMemory: filtro por usuário e contagem de NTs por categoria.
// FK para app_user não é aplicada pelo InMemory; o índice único também não, por isso só o comportamento de consulta é conferido
public sealed class UserCategoryRepositoryTests : IDisposable
{
    private readonly NtRadarDbContext _context;

    public UserCategoryRepositoryTests()
    {
        _context = new NtRadarDbContext(new DbContextOptionsBuilder<NtRadarDbContext>()
            .UseInMemoryDatabase($"ntradar-usercategory-{Guid.NewGuid()}")
            .Options);
        _context.Database.EnsureCreated();
    }

    public void Dispose() => _context.Dispose();

    [Fact]
    public async Task ListAsync_ReturnsOnlyTheUsersRows()
    {
        Guid user = Guid.NewGuid();
        Guid other = Guid.NewGuid();
        Guid categoryId = _context.Categories.First().Id;
        UserCategoryRepository repository = new(_context);
        repository.Add(UserCategory.Create(user, categoryId));
        repository.Add(UserCategory.Create(other, categoryId));
        await _context.SaveChangesAsync();

        IReadOnlyList<UserCategory> rows = await repository.ListAsync(user);

        Assert.Equal(user, Assert.Single(rows).UserId);
    }

    [Fact]
    public async Task Remove_DeletesTheRowOnSave()
    {
        Guid user = Guid.NewGuid();
        UserCategoryRepository repository = new(_context);
        repository.Add(UserCategory.Create(user, _context.Categories.First().Id));
        await _context.SaveChangesAsync();

        repository.Remove((await repository.ListAsync(user)).Single());
        await _context.SaveChangesAsync();

        Assert.Empty(await repository.ListAsync(user));
    }

    [Fact]
    public async Task CountNotesAsync_GroupsNotesByCategory()
    {
        Category nfe = _context.Categories.Single(category => category.Code == "NFE");
        _context.Add(TechnicalNote.Create("2026.001", "A", nfe.Id));
        _context.Add(TechnicalNote.Create("2026.002", "B", nfe.Id));
        await _context.SaveChangesAsync();

        IReadOnlyDictionary<Guid, int> counts = await new CategoryRepository(_context).CountNotesAsync();

        Assert.Equal(2, counts[nfe.Id]);
        Assert.Single(counts);
    }
}
