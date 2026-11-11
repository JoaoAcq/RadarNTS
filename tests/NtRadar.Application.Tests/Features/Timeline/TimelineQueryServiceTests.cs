using Microsoft.Extensions.Time.Testing;
using NtRadar.Application.Features.Timeline;
using NtRadar.Application.Tests.Fakes;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Application.Tests.Features.Timeline;

// Cronograma (T-407/T-405): só marcos vigentes (MilestoneTimeline), período e KPIs com "hoje" em Brasília,
// filtros de categoria/tipo e categorias do Perfil como padrão
public sealed class TimelineQueryServiceTests
{
    // 02:30 UTC de 23/10 = 23:30 de 22/10 em Brasília
    private static readonly DateOnly Today = new(2026, 10, 22);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 10, 23, 2, 30, 0, TimeSpan.Zero));
    private readonly FakeNoteReadRepository _repository = new();

    private TimelineQueryService CreateService() => new(_repository, _time);

    private Milestone _replaced = null!;
    private Milestone _yesterday = null!;
    private Milestone _today = null!;
    private Milestone _in30Days = null!;
    private Milestone _in31Days = null!;
    private Milestone _cteProduction = null!;
    private Milestone _mdfePast = null!;

    // NF-e: v1.00 substituída pela v1.10 (marcos de ontem, hoje, +30 e +31 dias); CT-e: produção em +10 dias;
    // MDF-e: marco passado e versão nova sem análise (os marcos da anterior continuam vigentes)
    private void SeedNotes()
    {
        NoteFixture nfe = NoteFixture.Create("2026.001", NoteFixture.Nfe);
        NoteVersion nfeV1 = nfe.AddVersion("1.00", new DateOnly(2026, 9, 1));
        NoteVersion nfeV2 = nfe.AddVersion("1.10", new DateOnly(2026, 10, 1));
        _replaced = nfe.AddMilestone(nfeV1, new DateOnly(2026, 10, 30), MilestoneType.Homologation, "Substituído");
        _yesterday = nfe.AddMilestone(nfeV2, Today.AddDays(-1), MilestoneType.Homologation, "Ontem");
        _today = nfe.AddMilestone(nfeV2, Today, MilestoneType.Production, "Hoje");
        _in30Days = nfe.AddMilestone(nfeV2, Today.AddDays(30), MilestoneType.Mandatory, "Em 30 dias");
        _in31Days = nfe.AddMilestone(nfeV2, Today.AddDays(31), MilestoneType.Mandatory, "Em 31 dias");

        NoteFixture cte = NoteFixture.Create("2026.002", NoteFixture.Cte);
        NoteVersion cteV1 = cte.AddVersion("1.00", new DateOnly(2026, 10, 5));
        _cteProduction = cte.AddMilestone(cteV1, Today.AddDays(10), MilestoneType.Production, "Produção CT-e");

        NoteFixture mdfe = NoteFixture.Create("2026.003", NoteFixture.Mdfe);
        NoteVersion mdfeV1 = mdfe.AddVersion("1.00", new DateOnly(2026, 6, 1));
        mdfe.AddVersion("1.10", new DateOnly(2026, 10, 10), AnalysisStatus.Pending);
        _mdfePast = mdfe.AddMilestone(mdfeV1, new DateOnly(2026, 8, 1), MilestoneType.Production, "Produção MDF-e");

        _repository.Sources.AddRange([nfe.ToSource(), cte.ToSource(), mdfe.ToSource()]);
    }

    // F-002: NT conjunta (mesmo PDF no NF-e e no CT-e) aparece uma vez com todas as categorias e em cada filtro
    [Fact]
    public async Task JointNote_SamePdfInTwoCategories_ShowsTheMilestoneOnce()
    {
        string hash = new('a', 64);
        NoteFixture nfe = NoteFixture.Create("NTC 2025.001", NoteFixture.Nfe);
        nfe.AddMilestone(nfe.AddVersion(null, new DateOnly(2025, 5, 8), pdfSha256: hash), Today.AddDays(5), MilestoneType.Production, "CNPJ alfanumérico");
        NoteFixture cte = NoteFixture.Create("NTC 2025.001", NoteFixture.Cte);
        cte.AddMilestone(cte.AddVersion(null, new DateOnly(2025, 5, 8), pdfSha256: hash), Today.AddDays(5), MilestoneType.Production, "CNPJ alfanumérico");
        _repository.Sources.AddRange([nfe.ToSource(), cte.ToSource()]);

        TimelineDto all = await CreateService().GetTimelineAsync(new TimelineQuery());

        TimelineItemDto item = Assert.Single(all.Items);
        Assert.Equal("CTE", item.Category.Code);
        Assert.Equal(1, all.Kpis.Found);
    }

    [Fact]
    public async Task Upcoming_IsTheDefault_OnlyEffectiveMilestonesFromTodayInBrazil_Ascending()
    {
        SeedNotes();

        TimelineDto timeline = await CreateService().GetTimelineAsync(new TimelineQuery());

        Assert.Equal(Today, timeline.Today);
        Assert.Equal([_today.Id, _cteProduction.Id, _in30Days.Id, _in31Days.Id], timeline.Items.Select(item => item.MilestoneId));
        Assert.DoesNotContain(timeline.Items, item => item.MilestoneId == _replaced.Id);
        Assert.Empty(timeline.CategoryCodes);
        Assert.False(timeline.UsesPreferredCategories);
    }

    [Fact]
    public async Task Item_CarriesNoteVersionCategoryAndDaysUntil()
    {
        SeedNotes();

        TimelineDto timeline = await CreateService().GetTimelineAsync(new TimelineQuery());

        TimelineItemDto item = timeline.Items.Single(i => i.MilestoneId == _cteProduction.Id);
        Assert.Equal(Today.AddDays(10), item.Date);
        Assert.Equal(MilestoneType.Production, item.Type);
        Assert.Equal("Produção CT-e", item.Description);
        Assert.Equal(10, item.DaysUntil);
        Assert.Equal("2026.002", item.NoteNumber);
        Assert.Equal("Nota 2026.002", item.NoteTitle);
        Assert.Equal(NoteFixture.Cte, item.Category);
        Assert.Equal("1.00", item.Version);
        Assert.Equal(_cteProduction.NoteVersionId, item.NoteVersionId);
    }

    [Fact]
    public async Task Kpis_CountEffectiveMilestones_WithTheThirtyDayWindowInBrazilTime()
    {
        SeedNotes();

        TimelineDto timeline = await CreateService().GetTimelineAsync(new TimelineQuery { Period = TimelinePeriod.Past });

        // Vigentes: ontem, hoje, +30, +31, CT-e +10, MDF-e passado (o substituído não conta)
        Assert.Equal(new TimelineKpisDto(Found: 6, Next30Days: 3, Upcoming: 4, Past: 2), timeline.Kpis);
    }

    [Fact]
    public async Task Next30Days_IncludesTodayAndTheThirtiethDay_ButNotTheThirtyFirst()
    {
        SeedNotes();

        TimelineDto timeline = await CreateService().GetTimelineAsync(new TimelineQuery { Period = TimelinePeriod.Next30Days });

        Assert.Equal([_today.Id, _cteProduction.Id, _in30Days.Id], timeline.Items.Select(item => item.MilestoneId));
    }

    [Fact]
    public async Task Past_IsMostRecentFirst_AndAllIsAscending()
    {
        SeedNotes();

        TimelineDto past = await CreateService().GetTimelineAsync(new TimelineQuery { Period = TimelinePeriod.Past });
        TimelineDto all = await CreateService().GetTimelineAsync(new TimelineQuery { Period = TimelinePeriod.All });

        Assert.Equal([_yesterday.Id, _mdfePast.Id], past.Items.Select(item => item.MilestoneId));
        Assert.Equal(6, all.Items.Count);
        Assert.Equal(all.Items.OrderBy(item => item.Date).Select(item => item.MilestoneId), all.Items.Select(item => item.MilestoneId));
        Assert.Equal(_mdfePast.Id, all.Items[0].MilestoneId);
    }

    [Fact]
    public async Task TypeFilter_AppliesToItemsAndKpis()
    {
        SeedNotes();

        TimelineDto timeline = await CreateService().GetTimelineAsync(new TimelineQuery { Type = MilestoneType.Production, Period = TimelinePeriod.All });

        Assert.Equal([_mdfePast.Id, _today.Id, _cteProduction.Id], timeline.Items.Select(item => item.MilestoneId));
        Assert.Equal(new TimelineKpisDto(3, 2, 2, 1), timeline.Kpis);
    }

    [Fact]
    public async Task ExplicitCategories_AreNormalizedAndApplied()
    {
        SeedNotes();

        TimelineDto timeline = await CreateService().GetTimelineAsync(new TimelineQuery { CategoryCodes = [" cte "], Period = TimelinePeriod.All });

        Assert.Equal([_cteProduction.Id], timeline.Items.Select(item => item.MilestoneId));
        Assert.Equal(["CTE"], timeline.CategoryCodes);
        Assert.False(timeline.UsesPreferredCategories);
    }

    [Fact]
    public async Task WithUser_DefaultsToThePreferredCategories()
    {
        SeedNotes();
        Guid userId = Guid.NewGuid();
        _repository.Preferences[userId] = ["MDFE", "CTE"];

        TimelineDto timeline = await CreateService().GetTimelineAsync(new TimelineQuery { UserId = userId, Period = TimelinePeriod.All });

        Assert.True(timeline.UsesPreferredCategories);
        Assert.Equal(["MDFE", "CTE"], timeline.CategoryCodes);
        Assert.Equal([_mdfePast.Id, _cteProduction.Id], timeline.Items.Select(item => item.MilestoneId));
    }

    [Fact]
    public async Task ExplicitCategoriesOrIncludeAll_OverrideThePreferences()
    {
        SeedNotes();
        Guid userId = Guid.NewGuid();
        _repository.Preferences[userId] = ["MDFE"];

        TimelineDto explicitCategories = await CreateService().GetTimelineAsync(new TimelineQuery { UserId = userId, CategoryCodes = ["NFE"] });
        TimelineDto all = await CreateService().GetTimelineAsync(new TimelineQuery { UserId = userId, IncludeAllCategories = true, Period = TimelinePeriod.All });

        Assert.Equal(["NFE"], explicitCategories.CategoryCodes);
        Assert.False(explicitCategories.UsesPreferredCategories);
        Assert.Empty(all.CategoryCodes);
        Assert.False(all.UsesPreferredCategories);
        Assert.Equal(6, all.Items.Count);
    }

    [Fact]
    public async Task WithUserWithoutPreferences_ShowsAllCategories()
    {
        SeedNotes();

        TimelineDto timeline = await CreateService().GetTimelineAsync(new TimelineQuery { UserId = Guid.NewGuid(), Period = TimelinePeriod.All });

        Assert.False(timeline.UsesPreferredCategories);
        Assert.Empty(timeline.CategoryCodes);
        Assert.Equal(6, timeline.Items.Count);
    }
}
