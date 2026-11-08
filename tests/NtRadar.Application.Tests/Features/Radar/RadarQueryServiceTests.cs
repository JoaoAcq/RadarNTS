using Microsoft.Extensions.Time.Testing;
using NtRadar.Application.Features.Radar;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Application.Tests.Fakes;
using NtRadar.Application.Tests.Features.TechnicalNotes.Queries;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Application.Tests.Features.Radar;

// Radar (T-407/T-402): KPIs (contagens do banco + marcos vigentes nos próximos 30 dias em Brasília),
// publicações recentes (busca ordenada pelas mais recentes) e a faixa dos próximos marcos
public sealed class RadarQueryServiceTests
{
    // 02:30 UTC de 23/10 = 23:30 de 22/10 em Brasília
    private static readonly DateOnly Today = new(2026, 10, 22);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 10, 23, 2, 30, 0, TimeSpan.Zero));
    private readonly FakeNoteReadRepository _repository = new();

    private RadarQueryService CreateService() => new(_repository, new TechnicalNoteQueryService(_repository, _time), _time);

    [Fact]
    public async Task Kpis_CombineCounts_WithEffectiveMilestonesInTheNext30DaysInBrazilTime()
    {
        _repository.Counts = new NoteCounts(MonitoredNotes: 12, CompletedAnalyses: 9, CategoriesCovered: 3, TotalCategories: 4);

        NoteFixture note = NoteFixture.Create("2026.001");
        NoteVersion v1 = note.AddVersion("1.00", new DateOnly(2026, 9, 1));
        NoteVersion v2 = note.AddVersion("1.10", new DateOnly(2026, 10, 1));
        note.AddMilestone(v1, Today.AddDays(5), MilestoneType.Homologation, "Substituído");
        note.AddMilestone(v2, Today.AddDays(-1), MilestoneType.Homologation, "Ontem (passou no horário de Brasília)");
        note.AddMilestone(v2, Today, MilestoneType.Production, "Hoje (em UTC já seria ontem)");
        note.AddMilestone(v2, Today.AddDays(30), MilestoneType.Mandatory, "Último dia da janela");
        note.AddMilestone(v2, Today.AddDays(31), MilestoneType.Mandatory, "Fora da janela");
        _repository.Sources.Add(note.ToSource());

        RadarSummaryDto summary = await CreateService().GetRadarSummaryAsync();

        Assert.Equal(new RadarKpisDto(12, 9, 2, 3, 4), summary.Kpis);
        Assert.Equal(Today, summary.Today);
    }

    [Fact]
    public async Task RecentPublications_SearchTheMostRecentNotes_WithTheRequestedCount()
    {
        NoteFixture note = NoteFixture.Create("2026.004");
        NoteVersion version = note.AddVersion("1.00", new DateOnly(2026, 10, 1));
        _repository.SearchResult = new NoteSearchPage([TechnicalNoteSearchTests.Row(note, version, TechnicalNoteSearchTests.Content("Manchete"))], 30);

        RadarSummaryDto summary = await CreateService().GetRadarSummaryAsync(recentCount: 3);

        NoteSearchCriteria criteria = Assert.Single(_repository.SearchCalls);
        Assert.Equal(TechnicalNoteOrder.Recent, criteria.Order);
        Assert.Equal(0, criteria.Skip);
        Assert.Equal(3, criteria.Take);
        Assert.Null(criteria.Text);
        Assert.Empty(criteria.CategoryCodes);
        Assert.Equal("Manchete", Assert.Single(summary.RecentPublications).Headline);
    }

    [Fact]
    public async Task UpcomingMilestones_AreTheNearestEffectiveFromToday_AcrossCategories()
    {
        NoteFixture nfe = NoteFixture.Create("2026.001", NoteFixture.Nfe);
        NoteVersion nfeVersion = nfe.AddVersion("1.00", new DateOnly(2026, 9, 1));
        nfe.AddMilestone(nfeVersion, Today.AddDays(-2), MilestoneType.Homologation, "Passado");
        Milestone first = nfe.AddMilestone(nfeVersion, Today, MilestoneType.Homologation, "Hoje");
        Milestone third = nfe.AddMilestone(nfeVersion, Today.AddDays(40), MilestoneType.Production, "Em 40 dias");
        nfe.AddMilestone(nfeVersion, Today.AddDays(90), MilestoneType.Mandatory, "Em 90 dias");

        NoteFixture cte = NoteFixture.Create("2026.002", NoteFixture.Cte);
        NoteVersion cteVersion = cte.AddVersion("1.00", new DateOnly(2026, 9, 1));
        Milestone second = cte.AddMilestone(cteVersion, Today.AddDays(3), MilestoneType.Production, "Em 3 dias");
        _repository.Sources.AddRange([nfe.ToSource(), cte.ToSource()]);

        RadarSummaryDto summary = await CreateService().GetRadarSummaryAsync(upcomingCount: 3);

        Assert.Equal([first.Id, second.Id, third.Id], summary.UpcomingMilestones.Select(item => item.MilestoneId));
        Assert.Equal([0, 3, 40], summary.UpcomingMilestones.Select(item => item.DaysUntil));
        Assert.Equal("CTE", summary.UpcomingMilestones[1].Category.Code);
    }

    [Fact]
    public async Task EmptyDatabase_ReturnsZeroedSummary()
    {
        RadarSummaryDto summary = await CreateService().GetRadarSummaryAsync();

        Assert.Equal(new RadarKpisDto(0, 0, 0, 0, 0), summary.Kpis);
        Assert.Empty(summary.RecentPublications);
        Assert.Empty(summary.UpcomingMilestones);
    }
}
