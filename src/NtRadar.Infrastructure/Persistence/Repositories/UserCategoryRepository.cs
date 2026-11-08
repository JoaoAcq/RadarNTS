using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;

namespace NtRadar.Infrastructure.Persistence.Repositories;

// Categorias acompanhadas (T-503): carga rastreada para o Remove/Add ser gravado pelo SaveChanges da unidade de trabalho.
// O índice único (UserId, CategoryId) impede a mesma categoria duas vezes para o usuário
public sealed class UserCategoryRepository(NtRadarDbContext context) : IUserCategoryRepository
{
    public async Task<IReadOnlyList<UserCategory>> ListAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        return await context.UserCategories
            .Where(userCategory => userCategory.UserId == userId)
            .ToListAsync(cancellationToken);
    }

    public void Add(UserCategory userCategory)
    {
        context.UserCategories.Add(userCategory);
    }

    public void Remove(UserCategory userCategory)
    {
        context.UserCategories.Remove(userCategory);
    }
}
