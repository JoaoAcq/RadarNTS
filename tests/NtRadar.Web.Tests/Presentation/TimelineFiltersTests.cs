using NtRadar.Application.Features.Timeline;
using NtRadar.Domain.Enums;
using NtRadar.Web.Presentation;

namespace NtRadar.Web.Tests.Presentation;

// Estado do Cronograma na URL: leitura tolerante e geração de links sem valores padrão
public class TimelineFiltersTests
{
    [Fact]
    public void Parse_NothingInformed_UsesDefaults()
    {
        TimelineFilters filters = TimelineFilters.Parse(null, null, null);

        Assert.Null(filters.Category);
        Assert.False(filters.AllCategories);
        Assert.Null(filters.Type);
        Assert.Equal(TimelinePeriod.Upcoming, filters.Period);
    }

    [Theory]
    [InlineData("proximos", TimelinePeriod.Upcoming)]
    [InlineData("ocorridos", TimelinePeriod.Past)]
    [InlineData("todos", TimelinePeriod.All)]
    [InlineData("30dias", TimelinePeriod.Next30Days)]
    [InlineData("lixo", TimelinePeriod.Upcoming)]
    public void Parse_Period(string value, TimelinePeriod expected) =>
        Assert.Equal(expected, TimelineFilters.Parse(null, null, value).Period);

    [Theory]
    [InlineData("homologacao", MilestoneType.Homologation)]
    [InlineData("producao", MilestoneType.Production)]
    [InlineData("obrigatoriedade", MilestoneType.Mandatory)]
    public void Parse_Type(string value, MilestoneType expected) =>
        Assert.Equal(expected, TimelineFilters.Parse(null, value, null).Type);

    [Fact]
    public void Parse_UnknownTypeAndCategory_AreIgnored()
    {
        TimelineFilters filters = TimelineFilters.Parse("xyz", "xyz", null);

        Assert.Null(filters.Type);
        Assert.Null(filters.Category);
        Assert.False(filters.AllCategories);
    }

    [Fact]
    public void Parse_CategoryIsCaseInsensitiveAndNormalized() =>
        Assert.Equal("CTE", TimelineFilters.Parse("cte", null, null).Category);

    [Fact]
    public void Parse_TodasMeansAllCategories()
    {
        TimelineFilters filters = TimelineFilters.Parse("todas", null, null);

        Assert.True(filters.AllCategories);
        Assert.Null(filters.Category);
    }

    [Fact]
    public void ToUrl_DefaultsProduceBarePath() =>
        Assert.Equal("/cronograma", TimelineFilters.Default.ToUrl());

    [Fact]
    public void ToUrl_IncludesOnlyNonDefaultValues()
    {
        var filters = new TimelineFilters("CTE", false, MilestoneType.Production, TimelinePeriod.Past);

        Assert.Equal("/cronograma?categoria=CTE&tipo=producao&periodo=ocorridos", filters.ToUrl());
    }

    [Fact]
    public void ToUrl_AllCategoriesAnd30Days() =>
        Assert.Equal("/cronograma?categoria=todas&periodo=30dias",
            (TimelineFilters.Default with { AllCategories = true, Period = TimelinePeriod.Next30Days }).ToUrl());
}
