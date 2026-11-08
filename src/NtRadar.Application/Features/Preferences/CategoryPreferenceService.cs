using NtRadar.Application.Common;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;

namespace NtRadar.Application.Features.Preferences;

// Categorias acompanhadas pelo usuário (T-503), usadas como padrão do Cronograma.
// Erros: DomainException (usuário vazio ou código de categoria desconhecido)
public sealed class CategoryPreferenceService(
    ICategoryRepository categories,
    IUserCategoryRepository userCategories,
    IUnitOfWork unitOfWork)
{
    // Códigos (maiúsculas, ordenados) das categorias acompanhadas; vazio = sem preferência
    public async Task<IReadOnlyList<string>> GetPreferredCategoriesAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        EnsureUser(userId);

        IReadOnlyList<UserCategory> preferences = await userCategories.ListAsync(userId, cancellationToken);
        IReadOnlyList<Category> all = await categories.ListAsync(cancellationToken);

        return all
            .Where(category => preferences.Any(preference => preference.CategoryId == category.Id))
            .Select(category => category.Code)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    // Todas as categorias (pelo nome) com a quantidade de NTs e a marca de acompanhada, para os interruptores
    public async Task<IReadOnlyList<CategoryPreferenceDto>> ListAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        EnsureUser(userId);

        IReadOnlyList<Category> all = await categories.ListAsync(cancellationToken);
        IReadOnlyDictionary<Guid, int> counts = await categories.CountNotesAsync(cancellationToken);
        IReadOnlyList<UserCategory> preferences = await userCategories.ListAsync(userId, cancellationToken);

        return all
            .Select(category => new CategoryPreferenceDto(
                category.Id,
                category.Code,
                category.Name,
                counts.GetValueOrDefault(category.Id),
                preferences.Any(preference => preference.CategoryId == category.Id)))
            .ToList();
    }

    // Substitui o conjunto: remove as que saíram, inclui as novas. Códigos sem diferenciar maiúsculas e sem repetição.
    // Corrida: o índice único (UserId, CategoryId) recusa a linha duplicada (ConflictException); uma nova tentativa
    // recarrega as linhas já gravadas pela outra sessão
    public async Task SetPreferredCategoriesAsync(SetPreferredCategoriesCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        EnsureUser(command.UserId);

        IReadOnlyList<Category> all = await categories.ListAsync(cancellationToken);
        HashSet<Guid> wanted = ResolveCategoryIds(command.CategoryCodes ?? [], all);

        try
        {
            await ApplyAsync(command.UserId, wanted, cancellationToken);
        }
        catch (ConflictException exception) when (exception.Reason == ConflictReason.Duplicate)
        {
            await ApplyAsync(command.UserId, wanted, cancellationToken);
        }
    }

    private async Task ApplyAsync(Guid userId, HashSet<Guid> wanted, CancellationToken cancellationToken)
    {
        IReadOnlyList<UserCategory> current = await userCategories.ListAsync(userId, cancellationToken);

        foreach (UserCategory preference in current.Where(preference => !wanted.Contains(preference.CategoryId)))
        {
            userCategories.Remove(preference);
        }

        foreach (Guid categoryId in wanted.Where(id => current.All(preference => preference.CategoryId != id)))
        {
            userCategories.Add(UserCategory.Create(userId, categoryId));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    // Valida tudo antes de alterar qualquer coisa
    private static HashSet<Guid> ResolveCategoryIds(IReadOnlyList<string> codes, IReadOnlyList<Category> all)
    {
        HashSet<Guid> ids = [];
        foreach (string code in codes)
        {
            string normalized = (code ?? "").Trim().ToUpperInvariant();
            Category category = all.FirstOrDefault(candidate => candidate.Code == normalized)
                ?? throw new DomainException("Categoria desconhecida.");
            ids.Add(category.Id);
        }

        return ids;
    }

    private static void EnsureUser(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("Usuário é obrigatório.");
        }
    }
}
