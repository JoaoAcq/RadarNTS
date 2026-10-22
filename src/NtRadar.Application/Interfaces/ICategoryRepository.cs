using NtRadar.Domain.Entities;

namespace NtRadar.Application.Interfaces;

// Categorias de documento fiscal; Add só marca para gravar (IUnitOfWork.SaveChangesAsync grava)
public interface ICategoryRepository
{
    // code já normalizado em maiúsculas, como Category grava
    Task<Category?> GetByCodeAsync(string code, CancellationToken cancellationToken = default);

    // Ordenadas pelo nome
    Task<IReadOnlyList<Category>> ListAsync(CancellationToken cancellationToken = default);

    void Add(Category category);
}
