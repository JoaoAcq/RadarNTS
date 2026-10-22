using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Domain.Tests.Entities;

// Testes da entidade Milestone (T-101): trecho de origem e correção manual
public class MilestoneTests
{
    private static readonly Guid VersionId = Guid.NewGuid();
    private static readonly DateOnly Date = new(2027, 3, 1);

    private static Milestone Create(string? sourceExcerpt = "Produção a partir de 01/03/2027")
    {
        return Milestone.Create(VersionId, Date, MilestoneType.Production, "Início em produção", sourceExcerpt);
    }

    [Fact]
    public void Create_ValidValues_SetsPropertiesAndIsNotCorrected()
    {
        Milestone milestone = Create();

        Assert.NotEqual(Guid.Empty, milestone.Id);
        Assert.Equal(VersionId, milestone.NoteVersionId);
        Assert.Equal(Date, milestone.Date);
        Assert.Equal(MilestoneType.Production, milestone.Type);
        Assert.Equal("Início em produção", milestone.Description);
        Assert.Equal("Produção a partir de 01/03/2027", milestone.SourceExcerpt);
        Assert.False(milestone.IsManuallyCorrected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Create_WithoutSourceExcerpt_StoresNull(string? sourceExcerpt)
    {
        Assert.Null(Create(sourceExcerpt).SourceExcerpt);
    }

    [Fact]
    public void Create_EmptyNoteVersionId_Throws()
    {
        Assert.Throws<DomainException>(() => Milestone.Create(Guid.Empty, Date, MilestoneType.Production, "Descrição", null));
    }

    [Fact]
    public void Create_DefaultDate_Throws()
    {
        Assert.Throws<DomainException>(() => Milestone.Create(VersionId, default, MilestoneType.Production, "Descrição", null));
    }

    [Fact]
    public void Create_UndefinedType_Throws()
    {
        Assert.Throws<DomainException>(() => Milestone.Create(VersionId, Date, (MilestoneType)99, "Descrição", null));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(null)]
    public void Create_BlankDescription_Throws(string? description)
    {
        Assert.Throws<DomainException>(() => Milestone.Create(VersionId, Date, MilestoneType.Production, description!, null));
    }

    [Fact]
    public void Correct_ValidValues_UpdatesAndMarksAsManuallyCorrected()
    {
        Milestone milestone = Create();
        DateOnly newDate = new(2027, 4, 6);

        milestone.Correct(newDate, MilestoneType.Mandatory, " Obrigatoriedade ");

        Assert.Equal(newDate, milestone.Date);
        Assert.Equal(MilestoneType.Mandatory, milestone.Type);
        Assert.Equal("Obrigatoriedade", milestone.Description);
        Assert.True(milestone.IsManuallyCorrected);
    }

    // Review da T-303: página do PDF onde o trecho de origem foi achado
    [Fact]
    public void Create_WithSourcePage_StoresIt()
    {
        Milestone milestone = Milestone.Create(VersionId, Date, MilestoneType.Production, "Produção", "trecho", sourcePage: 3);

        Assert.Equal(3, milestone.SourcePage);
        Assert.Null(Create().SourcePage);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_NonPositiveSourcePage_Throws(int page)
    {
        Assert.Throws<DomainException>(() => Milestone.Create(VersionId, Date, MilestoneType.Production, "Produção", "trecho", page));
    }

    [Fact]
    public void Create_SourcePageWithoutExcerpt_Throws()
    {
        Assert.Throws<DomainException>(() => Milestone.Create(VersionId, Date, MilestoneType.Production, "Produção", null, 2));
    }

    [Fact]
    public void Correct_KeepsSourceExcerpt()
    {
        Milestone milestone = Create();

        milestone.Correct(new DateOnly(2027, 4, 6), MilestoneType.Production, "Produção");

        Assert.Equal("Produção a partir de 01/03/2027", milestone.SourceExcerpt);
    }

    [Fact]
    public void Correct_InvalidValues_ThrowsAndKeepsOriginalState()
    {
        Milestone milestone = Create();

        Assert.Throws<DomainException>(() => milestone.Correct(new DateOnly(2027, 4, 6), MilestoneType.Production, " "));
        Assert.Throws<DomainException>(() => milestone.Correct(default, MilestoneType.Production, "Produção"));
        Assert.Throws<DomainException>(() => milestone.Correct(new DateOnly(2027, 4, 6), (MilestoneType)0, "Produção"));

        Assert.Equal(Date, milestone.Date);
        Assert.Equal(MilestoneType.Production, milestone.Type);
        Assert.Equal("Início em produção", milestone.Description);
        Assert.False(milestone.IsManuallyCorrected);
    }
}
