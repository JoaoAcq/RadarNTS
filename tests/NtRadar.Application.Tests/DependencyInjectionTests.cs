using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NtRadar.Application.Features.Analysis;
using NtRadar.Application.Features.Categories;
using NtRadar.Application.Features.Collection;
using NtRadar.Application.Features.PersonalTracking;
using NtRadar.Application.Features.Preferences;
using NtRadar.Application.Features.Radar;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Application.Features.Timeline;
using NtRadar.Application.Features.TechnicalNotes;
using NtRadar.Application.Interfaces;
using NtRadar.Application.Tests.Fakes;

namespace NtRadar.Application.Tests;

// AddApplication registra os casos de uso (os contratos vêm da Infrastructure; aqui, dos fakes)
public class DependencyInjectionTests
{
    [Fact]
    public void AddApplication_RegistersUseCaseServices()
    {
        InMemoryStore store = new();
        ServiceCollection services = new();
        services.AddSingleton<ICategoryRepository>(store);
        services.AddSingleton<ITechnicalNoteRepository>(store);
        services.AddSingleton<INoteVersionRepository>(store);
        services.AddSingleton<IMilestoneRepository>(store);
        services.AddSingleton<IUnitOfWork>(store);
        services.AddSingleton<IAnalysisRepository>(store);
        services.AddSingleton<ITrackingRepository>(store);
        services.AddSingleton<IUserCategoryRepository>(store);
        services.AddSingleton<INoteCleanupRepository>(new FakeNoteCleanupRepository());
        services.AddSingleton<IDuplicateNotesRepository>(new FakeDuplicateNotesRepository());
        services.AddSingleton<INoteReadRepository>(new FakeNoteReadRepository());
        services.AddSingleton<ICollectionRunRepository>(new FakeCollectionRunRepository());
        services.AddSingleton<INoteAnalyzer>(new FakeNoteAnalyzer());
        services.AddSingleton<IPdfTextExtractor>(new FakePdfTextExtractor());
        services.AddSingleton<IPdfDownloader>(new FakePdfDownloader());
        services.AddSingleton<INoteSourceScraper>(FakeScraper.Returning("nfe"));
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));

        services.AddApplication();

        using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using IServiceScope scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<CategoryService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<TechnicalNoteService>());
        Assert.IsType<CollectionService>(scope.ServiceProvider.GetRequiredService<ICollectionService>());
        Assert.IsType<AnalysisService>(scope.ServiceProvider.GetRequiredService<IAnalysisService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<AnalysisReviewService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<TrackingService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<CategoryPreferenceService>());
        Assert.IsType<RadarQueryService>(scope.ServiceProvider.GetRequiredService<IRadarQueryService>());
        Assert.IsType<TechnicalNoteQueryService>(scope.ServiceProvider.GetRequiredService<ITechnicalNoteQueryService>());
        Assert.IsType<TimelineQueryService>(scope.ServiceProvider.GetRequiredService<ITimelineQueryService>());
        Assert.IsType<CollectionStatusService>(scope.ServiceProvider.GetRequiredService<ICollectionStatusService>());
        Assert.Same(TimeProvider.System, provider.GetRequiredService<TimeProvider>());
    }
}
