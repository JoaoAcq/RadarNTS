using NtRadar.Application.Common;
using NtRadar.Application.Features.Preferences;
using NtRadar.Application.Tests.Fakes;
using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;

namespace NtRadar.Application.Tests.Features.Preferences;

// Testes das categorias acompanhadas do Perfil (T-503)
public class CategoryPreferenceServiceTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private readonly InMemoryStore _store = new();
    private readonly CategoryPreferenceService _service;
    private readonly Category _nfe;
    private readonly Category _cte;
    private readonly Category _mdfe;

    public CategoryPreferenceServiceTests()
    {
        _service = new CategoryPreferenceService(_store, _store, _store);
        _nfe = _store.SeedCategory("NFE", "NF-e/NFC-e");
        _cte = _store.SeedCategory("CTE", "CT-e");
        _mdfe = _store.SeedCategory("MDFE", "MDF-e");
    }

    private static SetPreferredCategoriesCommand Set(Guid userId, params string[] codes) => new(userId, codes);

    [Fact]
    public async Task GetPreferredCategoriesAsync_NoPreferences_ReturnsEmpty()
    {
        Assert.Empty(await _service.GetPreferredCategoriesAsync(UserId));
    }

    [Fact]
    public async Task SetPreferredCategoriesAsync_SavesTheChosenCategories()
    {
        await _service.SetPreferredCategoriesAsync(Set(UserId, "NFE", "CTE"));

        Assert.Equal(["CTE", "NFE"], await _service.GetPreferredCategoriesAsync(UserId));
        Assert.Equal(2, _store.UserCategories.Count);
        Assert.All(_store.UserCategories, row => Assert.Equal(UserId, row.UserId));
    }

    [Fact]
    public async Task SetPreferredCategoriesAsync_ReplacesThePreviousSet()
    {
        await _service.SetPreferredCategoriesAsync(Set(UserId, "NFE", "CTE"));

        await _service.SetPreferredCategoriesAsync(Set(UserId, "CTE", "MDFE"));

        Assert.Equal(["CTE", "MDFE"], await _service.GetPreferredCategoriesAsync(UserId));
        Assert.Equal(2, _store.UserCategories.Count);
    }

    [Fact]
    public async Task SetPreferredCategoriesAsync_SameSetTwice_DoesNotDuplicateRows()
    {
        await _service.SetPreferredCategoriesAsync(Set(UserId, "NFE"));
        await _service.SetPreferredCategoriesAsync(Set(UserId, "NFE"));

        Assert.Single(_store.UserCategories);
    }

    [Fact]
    public async Task SetPreferredCategoriesAsync_EmptyList_ClearsThePreferences()
    {
        await _service.SetPreferredCategoriesAsync(Set(UserId, "NFE", "CTE"));

        await _service.SetPreferredCategoriesAsync(Set(UserId));

        Assert.Empty(await _service.GetPreferredCategoriesAsync(UserId));
        Assert.Empty(_store.UserCategories);
    }

    [Fact]
    public async Task SetPreferredCategoriesAsync_IgnoresCaseAndRepeatedCodes()
    {
        await _service.SetPreferredCategoriesAsync(Set(UserId, "nfe", " NFE ", "Cte"));

        Assert.Equal(["CTE", "NFE"], await _service.GetPreferredCategoriesAsync(UserId));
        Assert.Equal(2, _store.UserCategories.Count);
    }

    [Fact]
    public async Task SetPreferredCategoriesAsync_UnknownCode_ThrowsAndKeepsThePreviousSet()
    {
        await _service.SetPreferredCategoriesAsync(Set(UserId, "NFE"));

        await Assert.ThrowsAsync<DomainException>(() => _service.SetPreferredCategoriesAsync(Set(UserId, "CTE", "XYZ")));

        Assert.Equal(["NFE"], await _service.GetPreferredCategoriesAsync(UserId));
    }

    [Fact]
    public async Task SetPreferredCategoriesAsync_EmptyUser_Throws()
    {
        await Assert.ThrowsAsync<DomainException>(() => _service.SetPreferredCategoriesAsync(Set(Guid.Empty, "NFE")));
        await Assert.ThrowsAsync<DomainException>(() => _service.GetPreferredCategoriesAsync(Guid.Empty));
        Assert.Empty(_store.UserCategories);
    }

    [Fact]
    public async Task SetPreferredCategoriesAsync_OtherUsers_AreIsolated()
    {
        Guid other = Guid.NewGuid();
        await _service.SetPreferredCategoriesAsync(Set(UserId, "NFE", "CTE"));
        await _service.SetPreferredCategoriesAsync(Set(other, "MDFE"));

        await _service.SetPreferredCategoriesAsync(Set(UserId));

        Assert.Empty(await _service.GetPreferredCategoriesAsync(UserId));
        Assert.Equal(["MDFE"], await _service.GetPreferredCategoriesAsync(other));
    }

    [Fact]
    public async Task SetPreferredCategoriesAsync_DuplicateRaceOnce_RetriesOnTheStoredRows()
    {
        // Outra sessão grava a mesma categoria entre a leitura e a gravação desta
        _store.SaveFailuresAt[1] = new ConflictException("duplicada", ConflictReason.Duplicate);

        await _service.SetPreferredCategoriesAsync(Set(UserId, "NFE"));

        Assert.Equal(["NFE"], await _service.GetPreferredCategoriesAsync(UserId));
    }

    [Fact]
    public async Task ListAsync_ReturnsAllCategoriesWithNoteCountsAndSelection()
    {
        _store.Notes.Add(TechnicalNote.Create("2026.001", "A", _nfe.Id));
        _store.Notes.Add(TechnicalNote.Create("2026.002", "B", _nfe.Id));
        _store.Notes.Add(TechnicalNote.Create("2026.003", "C", _cte.Id));
        await _service.SetPreferredCategoriesAsync(Set(UserId, "CTE"));
        await _service.SetPreferredCategoriesAsync(Set(Guid.NewGuid(), "NFE", "MDFE"));

        IReadOnlyList<CategoryPreferenceDto> list = await _service.ListAsync(UserId);

        Assert.Equal(["CT-e", "MDF-e", "NF-e/NFC-e"], list.Select(item => item.Name));
        Assert.Equal([1, 0, 2], list.Select(item => item.NoteCount));
        Assert.Equal([true, false, false], list.Select(item => item.Selected));
    }
}
