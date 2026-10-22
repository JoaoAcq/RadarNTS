using NtRadar.Application.Common;
using NtRadar.Application.Features.Categories;
using NtRadar.Application.Tests.Fakes;
using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;

namespace NtRadar.Application.Tests.Features.Categories;

// Testes do cadastro de categorias (T-104)
public class CategoryServiceTests
{
    private readonly InMemoryStore _store = new();
    private readonly CategoryService _service;

    public CategoryServiceTests()
    {
        _service = new CategoryService(_store, _store);
    }

    [Fact]
    public async Task RegisterAsync_NewCode_SavesNormalizedCategory()
    {
        CategoryDto result = await _service.RegisterAsync(new RegisterCategoryCommand(" bpe ", " BP-e "));

        Category saved = Assert.Single(_store.Categories);
        Assert.Equal(saved.Id, result.Id);
        Assert.Equal("BPE", result.Code);
        Assert.Equal("BP-e", result.Name);
        Assert.Equal(1, _store.SaveCount);
    }

    [Fact]
    public async Task RegisterAsync_ExistingCodeInAnotherCase_ThrowsAndSavesNothing()
    {
        _store.SeedCategory("NFE", "NF-e/NFC-e");

        ConflictException exception = await Assert.ThrowsAsync<ConflictException>(
            () => _service.RegisterAsync(new RegisterCategoryCommand("nfe", "Outra")));

        Assert.Equal("Já existe uma categoria com este código.", exception.Message);
        Assert.Single(_store.Categories);
        Assert.Equal(0, _store.SaveCount);
    }

    [Fact]
    public async Task RegisterAsync_BlankCode_ThrowsDomainException()
    {
        await Assert.ThrowsAsync<DomainException>(() => _service.RegisterAsync(new RegisterCategoryCommand(" ", "Nome")));
        Assert.Equal(0, _store.SaveCount);
    }

    [Fact]
    public async Task ListAsync_ReturnsCategoriesOrderedByName()
    {
        _store.SeedCategory("NFSE", "NFS-e Nacional");
        _store.SeedCategory("CTE", "CT-e");

        IReadOnlyList<CategoryDto> result = await _service.ListAsync();

        Assert.Equal(["CT-e", "NFS-e Nacional"], result.Select(category => category.Name));
    }
}
