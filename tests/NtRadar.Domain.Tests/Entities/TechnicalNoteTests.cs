using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;

namespace NtRadar.Domain.Tests.Entities;

// Testes da entidade TechnicalNote (T-101): número, título e categoria obrigatórios
public class TechnicalNoteTests
{
    private static readonly Guid CategoryId = Guid.NewGuid();

    [Fact]
    public void Create_ValidValues_SetsProperties()
    {
        TechnicalNote note = TechnicalNote.Create(" 2026.007 ", " Nota Técnica 2026.007 ", CategoryId);

        Assert.NotEqual(Guid.Empty, note.Id);
        Assert.Equal("2026.007", note.Number);
        Assert.Equal("Nota Técnica 2026.007", note.Title);
        Assert.Equal(CategoryId, note.CategoryId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(null)]
    public void Create_BlankNumber_Throws(string? number)
    {
        Assert.Throws<DomainException>(() => TechnicalNote.Create(number!, "Título", CategoryId));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(null)]
    public void Create_BlankTitle_Throws(string? title)
    {
        Assert.Throws<DomainException>(() => TechnicalNote.Create("2026.007", title!, CategoryId));
    }

    [Fact]
    public void Create_EmptyCategoryId_Throws()
    {
        Assert.Throws<DomainException>(() => TechnicalNote.Create("2026.007", "Título", Guid.Empty));
    }

    [Fact]
    public void ChangeTitle_ValidTitle_UpdatesTitle()
    {
        TechnicalNote note = TechnicalNote.Create("2026.007", "Título antigo", CategoryId);

        note.ChangeTitle(" Título novo ");

        Assert.Equal("Título novo", note.Title);
    }

    [Fact]
    public void ChangeTitle_BlankTitle_ThrowsAndKeepsTitle()
    {
        TechnicalNote note = TechnicalNote.Create("2026.007", "Título", CategoryId);

        Assert.Throws<DomainException>(() => note.ChangeTitle(" "));
        Assert.Equal("Título", note.Title);
    }
}
