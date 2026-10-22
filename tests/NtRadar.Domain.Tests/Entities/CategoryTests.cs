using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;

namespace NtRadar.Domain.Tests.Entities;

// Testes da entidade Category (T-101): código normalizado e nome obrigatório
public class CategoryTests
{
    [Fact]
    public void Create_ValidValues_SetsPropertiesAndId()
    {
        Category category = Category.Create("NFE", "NF-e/NFC-e");

        Assert.NotEqual(Guid.Empty, category.Id);
        Assert.Equal("NFE", category.Code);
        Assert.Equal("NF-e/NFC-e", category.Name);
    }

    [Fact]
    public void Create_CodeWithSpacesAndLowerCase_IsNormalized()
    {
        Category category = Category.Create("  cte ", " CT-e ");

        Assert.Equal("CTE", category.Code);
        Assert.Equal("CT-e", category.Name);
    }

    [Fact]
    public void Create_TwoCategories_HaveDistinctIds()
    {
        Assert.NotEqual(Category.Create("NFE", "NF-e").Id, Category.Create("CTE", "CT-e").Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Create_BlankCode_Throws(string? code)
    {
        Assert.Throws<DomainException>(() => Category.Create(code!, "NF-e"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Create_BlankName_Throws(string? name)
    {
        Assert.Throws<DomainException>(() => Category.Create("NFE", name!));
    }
}
