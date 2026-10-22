using NtRadar.Domain.Entities;

namespace NtRadar.Application.Features.Categories;

public sealed record CategoryDto(Guid Id, string Code, string Name)
{
    public static CategoryDto From(Category category)
    {
        return new CategoryDto(category.Id, category.Code, category.Name);
    }
}
