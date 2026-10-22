using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;

namespace NtRadar.Domain.Tests.Common;

// Testes da base Entity e da DomainException (T-101)
public class EntityTests
{
    [Fact]
    public void Entities_InheritFromEntity()
    {
        Assert.IsAssignableFrom<Entity>(Category.Create("NFE", "NF-e"));
    }

    [Fact]
    public void DomainException_KeepsMessage()
    {
        DomainException exception = new("mensagem");

        Assert.Equal("mensagem", exception.Message);
        Assert.IsAssignableFrom<Exception>(exception);
    }
}
