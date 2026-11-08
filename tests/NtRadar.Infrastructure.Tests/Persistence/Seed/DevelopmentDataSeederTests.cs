using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using NtRadar.Application.Features.Analysis;
using NtRadar.Application.Features.Radar;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Application.Features.Timeline;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;
using NtRadar.Infrastructure.Persistence;
using NtRadar.Infrastructure.Persistence.Entities;
using NtRadar.Infrastructure.Persistence.Repositories;
using NtRadar.Infrastructure.Persistence.Seed;

namespace NtRadar.Infrastructure.Tests.Persistence.Seed;

// Seed de desenvolvimento (T-407, F-04): dados fictícios genéricos, idempotente e só em Development
public sealed class DevelopmentDataSeederTests : IDisposable
{
    // 15:00 UTC = 12:00 em Brasília
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 10, 22, 15, 0, 0, TimeSpan.Zero));
    private readonly string _databaseName = $"ntradar-seed-{Guid.NewGuid()}";
    private readonly DbContextOptions<NtRadarDbContext> _options;
    private readonly NtRadarDbContext _context;

    public DevelopmentDataSeederTests()
    {
        _options = new DbContextOptionsBuilder<NtRadarDbContext>()
            .UseInMemoryDatabase(_databaseName)
            .Options;
        _context = new NtRadarDbContext(_options);
        _context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private Task<int> SeedAsync()
    {
        using NtRadarDbContext context = new(_options);
        return new DevelopmentDataSeeder(context, _time).SeedAsync();
    }

    [Fact]
    public async Task Seed_InsertsGenericExampleNotesInTheFourCategories()
    {
        int inserted = await SeedAsync();

        List<TechnicalNote> notes = await _context.TechnicalNotes.ToListAsync();
        Assert.Equal(8, inserted);
        Assert.Equal(8, notes.Count);
        Assert.All(notes, note => Assert.EndsWith("(exemplo)", note.Title, StringComparison.Ordinal));
        Assert.All(notes, note => Assert.StartsWith("EX ", note.Number, StringComparison.Ordinal));
        Assert.Equal(4, notes.Select(note => note.CategoryId).Distinct().Count());
        Assert.All(await _context.NoteVersions.ToListAsync(), version => Assert.Equal("example.com", version.PdfUrl.Host));
        Assert.True(await _context.NoteVersions.CountAsync() > notes.Count, "Algumas NTs devem ter várias versões.");
    }

    [Fact]
    public async Task Seed_CoversTheAnalysisAndMilestoneStates()
    {
        await SeedAsync();

        List<NoteVersion> versions = await _context.NoteVersions.ToListAsync();
        List<Milestone> milestones = await _context.Milestones.ToListAsync();
        DateOnly today = new(2026, 10, 22);

        Assert.Contains(versions, version => version.AnalysisStatus == AnalysisStatus.Failed && version.AnalysisAttempts > 1);
        Assert.Contains(versions, version => version.RequiresMilestoneReview);
        Assert.Contains(versions, version => version.AnalysisStatus == AnalysisStatus.Pending);
        Assert.DoesNotContain(versions, version => version.AnalysisStatus == AnalysisStatus.InProgress);
        Assert.Contains(milestones, milestone => milestone.Date < today);
        Assert.Contains(milestones, milestone => milestone.Date >= today && milestone.Date <= today.AddDays(30));
        Assert.Contains(milestones, milestone => milestone.Date > today.AddDays(30));
        Assert.Contains(milestones, milestone => milestone.IsManuallyCorrected);
        Assert.Contains(milestones, milestone => milestone.SourceExcerpt is not null && milestone.SourcePage is not null);

        // Toda versão concluída tem análise legível; há marcos não verificados, um deles promovido a um marco que existe
        List<Analysis> analyses = await _context.Analyses.ToListAsync();
        Assert.All(
            versions.Where(version => version.AnalysisStatus == AnalysisStatus.Completed),
            version => Assert.Contains(analyses, analysis => analysis.NoteVersionId == version.Id));
        List<NoteAnalysisContent> contents = [.. analyses.Select(analysis => NoteAnalysisContentJson.Deserialize(analysis.Content))];
        List<UnverifiedMilestone> unverified = [.. contents.SelectMany(content => content.UnverifiedMilestones)];
        Assert.Contains(unverified, item => item.PromotedMilestoneId is null);
        UnverifiedMilestone promoted = Assert.Single(unverified, item => item.PromotedMilestoneId is not null);
        Assert.Contains(milestones, milestone => milestone.Id == promoted.PromotedMilestoneId);

        // A execução de exemplo conta as versões realmente inseridas
        CollectionRunEntity run = Assert.Single(await _context.CollectionRuns.ToListAsync());
        Assert.Equal(await _context.NoteVersions.CountAsync(), run.NewVersions);
        Assert.Equal(8, run.NewNotes);
    }

    [Fact]
    public async Task Seed_Twice_DoesNotDuplicate()
    {
        await SeedAsync();
        (int Notes, int Versions, int Milestones, int Analyses, int Runs) before = await CountAllAsync();

        int insertedAgain = await SeedAsync();

        Assert.Equal(0, insertedAgain);
        Assert.Equal(before, await CountAllAsync());
    }

    // Os dados semeados passam pelas consultas reais das telas (Radar e Cronograma) sem erro e com marcos próximos
    [Fact]
    public async Task SeededData_FeedTheScreenQueries()
    {
        await SeedAsync();
        await using NtRadarDbContext context = new(_options);
        NoteReadRepository repository = new(context);
        TechnicalNoteQueryService technicalNotes = new(repository, _time);

        RadarSummaryDto radar = await new RadarQueryService(repository, technicalNotes, _time).GetRadarSummaryAsync();
        TimelineDto timeline = await new TimelineQueryService(repository, _time).GetTimelineAsync(new TimelineQuery { Period = TimelinePeriod.All });

        Assert.Equal(8, radar.Kpis.MonitoredNotes);
        Assert.Equal(4, radar.Kpis.CategoriesCovered);
        Assert.True(radar.Kpis.MilestonesNext30Days > 0);
        Assert.Equal(6, radar.RecentPublications.Count);
        Assert.NotEmpty(radar.UpcomingMilestones);
        Assert.True(timeline.Kpis.Past > 0);
        Assert.True(timeline.Kpis.Upcoming > 0);

        foreach (TechnicalNote note in await context.TechnicalNotes.ToListAsync())
        {
            Assert.NotNull(await technicalNotes.GetTechnicalNoteDetailAsync(note.Id));
        }
    }

    [Fact]
    public async Task SeedDevelopmentDataAsync_RunsInDevelopment()
    {
        await using ServiceProvider provider = BuildProvider(Environments.Development);

        int inserted = await provider.SeedDevelopmentDataAsync();

        Assert.Equal(8, inserted);
        Assert.Equal(8, await _context.TechnicalNotes.CountAsync());
    }

    [Fact]
    public async Task SeedDevelopmentDataAsync_RefusesOutsideDevelopment()
    {
        await using ServiceProvider provider = BuildProvider(Environments.Production);

        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.SeedDevelopmentDataAsync());
        Assert.Equal(0, await _context.TechnicalNotes.CountAsync());
    }

    // Sem IHostEnvironment registrado o seed não roda (falha fechada)
    [Fact]
    public async Task SeedDevelopmentDataAsync_WithoutHostEnvironment_Throws()
    {
        ServiceCollection services = new();
        services.AddDbContext<NtRadarDbContext>(options => options.UseInMemoryDatabase(_databaseName));
        await using ServiceProvider provider = services.BuildServiceProvider();

        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.SeedDevelopmentDataAsync());
        Assert.Equal(0, await _context.TechnicalNotes.CountAsync());
    }

    private ServiceProvider BuildProvider(string environment)
    {
        ServiceCollection services = new();
        services.AddDbContext<NtRadarDbContext>(options => options.UseInMemoryDatabase(_databaseName));
        services.AddSingleton<TimeProvider>(_time);
        services.AddSingleton<IHostEnvironment>(new FakeHostEnvironment(environment));
        return services.BuildServiceProvider();
    }

    private async Task<(int, int, int, int, int)> CountAllAsync()
    {
        await using NtRadarDbContext context = new(_options);
        return (
            await context.TechnicalNotes.CountAsync(),
            await context.NoteVersions.CountAsync(),
            await context.Milestones.CountAsync(),
            await context.Analyses.CountAsync(),
            await context.CollectionRuns.CountAsync());
    }

    private sealed class FakeHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;

        public string ApplicationName { get; set; } = "NtRadar.Tests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
