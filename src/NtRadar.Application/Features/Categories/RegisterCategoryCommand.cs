namespace NtRadar.Application.Features.Categories;

// Cadastro de categoria além das 4 da D-09 (essas já vêm semeadas pela migration SeedCategories)
public sealed record RegisterCategoryCommand(string Code, string Name);
