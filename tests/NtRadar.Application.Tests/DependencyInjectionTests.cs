using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.Categories;
using NtRadar.Application.Features.TechnicalNotes;
using NtRadar.Application.Interfaces;
using NtRadar.Application.Tests.Fakes;

namespace NtRadar.Application.Tests;

// AddApplication registra os casos de uso da T-104 (os contratos vêm da Infrastructure; aqui, do fake)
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

        services.AddApplication();

        using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using IServiceScope scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<CategoryService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<TechnicalNoteService>());
    }
}
