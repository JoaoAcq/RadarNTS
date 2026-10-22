using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;

namespace NtRadar.Infrastructure.Persistence.Repositories;

public sealed class CategoryRepository(NtRadarDbContext context) : ICategoryRepository
{
    // O código já chega em maiúsculas (como Category grava): igualdade simples usa o índice único
    public Task<Category?> GetByCodeAsync(string code, CancellationToken cancellationToken = default)
    {
        return context.Categories.SingleOrDefaultAsync(category => category.Code == code, cancellationToken);
    }

    public async Task<IReadOnlyList<Category>> ListAsync(CancellationToken cancellationToken = default)
    {
        return await context.Categories
            .AsNoTracking()
            .OrderBy(category => category.Name)
            .ToListAsync(cancellationToken);
    }

    public void Add(Category category)
    {
        context.Categories.Add(category);
    }
}
