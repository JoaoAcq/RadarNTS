using NtRadar.Domain.Entities;

namespace NtRadar.Application.Interfaces;

// Categorias de documento fiscal; Add só marca para gravar (IUnitOfWork.SaveChangesAsync grava)
public interface ICategoryRepository
{
    // code já normalizado em maiúsculas, como Category grava
    Task<Category?> GetByCodeAsync(string code, CancellationToken cancellationToken = default);

    // Ordenadas pelo nome
    Task<IReadOnlyList<Category>> ListAsync(CancellationToken cancellationToken = default);

    // Quantidade de NTs de cada categoria (T-503); categorias sem NT ficam fora do dicionário
    Task<IReadOnlyDictionary<Guid, int>> CountNotesAsync(CancellationToken cancellationToken = default);

    void Add(Category category);
}
