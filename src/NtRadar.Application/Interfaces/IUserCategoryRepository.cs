using NtRadar.Domain.Entities;

namespace NtRadar.Application.Interfaces;

// Categorias acompanhadas do usuário (T-503); Add/Remove só marcam para gravar (IUnitOfWork.SaveChangesAsync grava)
public interface IUserCategoryRepository
{
    // Rastreadas (caminho de alteração); só as do usuário informado
    Task<IReadOnlyList<UserCategory>> ListAsync(Guid userId, CancellationToken cancellationToken = default);

    void Add(UserCategory userCategory);

    void Remove(UserCategory userCategory);
}
