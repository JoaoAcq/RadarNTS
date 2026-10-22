using NtRadar.Domain.Common;

namespace NtRadar.Domain.Entities;

// Categoria de documento fiscal (ex.: Code "NFE", Name "NF-e/NFC-e"); casa com o CategoryCode dos scrapers
public sealed class Category : Entity
{
    // Construtor para o EF Core (T-103)
    private Category()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    private Category(string code, string name)
    {
        Code = code;
        Name = name;
    }

    public string Code { get; private set; }

    public string Name { get; private set; }

    // O código é normalizado para maiúsculas sem espaços nas pontas
    public static Category Create(string code, string name)
    {
        string normalizedCode = Guard.NotBlank(code, "Código da categoria").ToUpperInvariant();
        return new Category(normalizedCode, Guard.NotBlank(name, "Nome da categoria"));
    }
}
