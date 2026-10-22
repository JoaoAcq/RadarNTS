using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;

namespace NtRadar.Domain.Tests.Entities;

// Testes da entidade UserCategory (T-101): vínculo entre usuário (Identity) e categoria acompanhada
public class UserCategoryTests
{
    [Fact]
    public void Create_ValidIds_SetsProperties()
    {
        Guid userId = Guid.NewGuid();
        Guid categoryId = Guid.NewGuid();

        UserCategory userCategory = UserCategory.Create(userId, categoryId);

        Assert.NotEqual(Guid.Empty, userCategory.Id);
        Assert.Equal(userId, userCategory.UserId);
        Assert.Equal(categoryId, userCategory.CategoryId);
    }

    [Fact]
    public void Create_EmptyUserId_Throws()
    {
        Assert.Throws<DomainException>(() => UserCategory.Create(Guid.Empty, Guid.NewGuid()));
    }

    [Fact]
    public void Create_EmptyCategoryId_Throws()
    {
        Assert.Throws<DomainException>(() => UserCategory.Create(Guid.NewGuid(), Guid.Empty));
    }
}
