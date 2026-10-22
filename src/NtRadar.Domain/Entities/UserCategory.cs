using NtRadar.Domain.Common;

namespace NtRadar.Domain.Entities;

// Categoria acompanhada por um usuário (Perfil)
// O usuário vive no ASP.NET Core Identity (Infrastructure, T-105); o domínio só guarda o UserId
public sealed class UserCategory : Entity
{
    // Construtor para o EF Core (T-103)
    private UserCategory()
    {
    }

    private UserCategory(Guid userId, Guid categoryId)
    {
        UserId = userId;
        CategoryId = categoryId;
    }

    public Guid UserId { get; private set; }

    public Guid CategoryId { get; private set; }

    public static UserCategory Create(Guid userId, Guid categoryId)
    {
        return new UserCategory(
            Guard.NotEmpty(userId, "Usuário"),
            Guard.NotEmpty(categoryId, "Categoria"));
    }
}
