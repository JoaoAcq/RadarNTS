using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Interfaces;
using NtRadar.Infrastructure.Persistence;
using NtRadar.Infrastructure.Persistence.Repositories;

namespace NtRadar.Infrastructure.Tests.Persistence;

// Registro do DbContext no AddInfrastructure: nada conecta no banco ao montar os serviços
public sealed class PersistenceRegistrationTests
{
    [Fact]
    public void AddInfrastructure_RegistersDbContextWithDefaultConnectionString()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=localhost;Database=ntradar_registration_tests",
            })
            .Build();

        using ServiceProvider provider = new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();

        NtRadarDbContext context = scope.ServiceProvider.GetRequiredService<NtRadarDbContext>();

        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", context.Database.ProviderName);
        Assert.Equal("Host=localhost;Database=ntradar_registration_tests", context.Database.GetConnectionString());
    }

    // T-104: contratos da Application implementados com o NtRadarDbContext do escopo
    [Theory]
    [InlineData(typeof(ICategoryRepository), typeof(CategoryRepository))]
    [InlineData(typeof(ITechnicalNoteRepository), typeof(TechnicalNoteRepository))]
    [InlineData(typeof(INoteVersionRepository), typeof(NoteVersionRepository))]
    [InlineData(typeof(IMilestoneRepository), typeof(MilestoneRepository))]
    [InlineData(typeof(IAnalysisRepository), typeof(AnalysisRepository))]
    [InlineData(typeof(ITrackingRepository), typeof(TrackingRepository))]
    [InlineData(typeof(IUserCategoryRepository), typeof(UserCategoryRepository))]
    [InlineData(typeof(INoteCleanupRepository), typeof(NoteCleanupRepository))]
    [InlineData(typeof(IDuplicateNotesRepository), typeof(DuplicateNotesRepository))]
    [InlineData(typeof(IUnitOfWork), typeof(UnitOfWork))]
    [InlineData(typeof(INoteReadRepository), typeof(NoteReadRepository))]
    [InlineData(typeof(ICollectionRunRepository), typeof(CollectionRunRepository))]
    public void AddInfrastructure_RegistersPersistenceContractsAsScoped(Type contract, Type implementation)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=localhost;Database=ntradar_registration_tests",
            })
            .Build();

        ServiceCollection services = new();
        services.AddInfrastructure(configuration);

        ServiceDescriptor descriptor = Assert.Single(services, d => d.ServiceType == contract);
        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);

        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();
        Assert.IsType(implementation, scope.ServiceProvider.GetRequiredService(contract));
    }

    [Fact]
    public void AddInfrastructure_WithoutConnectionString_DoesNotFailUntilTheContextIsUsed()
    {
        IConfiguration configuration = new ConfigurationBuilder().Build();

        // Montar o container não exige connection string (o smoke test da Web sobe sem banco)
        using ServiceProvider provider = new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => scope.ServiceProvider.GetRequiredService<NtRadarDbContext>().Database.ProviderName);

        Assert.Contains("ConnectionStrings:Default", exception.Message);
    }
}
