using NtRadar.Application.Interfaces;
using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;

namespace NtRadar.Application.Features.Categories;

// Casos de uso de categoria (T-104): as 4 da D-09 vêm da migration SeedCategories; este cadastro inclui outras depois
public sealed class CategoryService(ICategoryRepository categories, IUnitOfWork unitOfWork)
{
    // Código único sem diferenciar maiúsculas (Category grava o código em maiúsculas)
    public async Task<CategoryDto> RegisterAsync(RegisterCategoryCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        // Category.Create valida e normaliza; a consulta usa o código já normalizado
        Category category = Category.Create(command.Code, command.Name);

        if (await categories.GetByCodeAsync(category.Code, cancellationToken) is not null)
        {
            throw new DomainException($"Já existe uma categoria com o código {category.Code}.");
        }

        categories.Add(category);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return CategoryDto.From(category);
    }

    public async Task<IReadOnlyList<CategoryDto>> ListAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Category> all = await categories.ListAsync(cancellationToken);
        return all.Select(CategoryDto.From).ToList();
    }
}
