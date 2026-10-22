using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.Categories;
using NtRadar.Application.Features.Collection;
using NtRadar.Application.Features.TechnicalNotes;

namespace NtRadar.Application;

public static class DependencyInjection
{
    // Registra os serviços da camada Application
    // Scoped: dependem dos repositórios e do IUnitOfWork (um DbContext por escopo/circuito, registrados pela Infrastructure)
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<CategoryService>();
        services.AddScoped<TechnicalNoteService>();

        // Coleta (T-205): o Worker cria um escopo por execução; scrapers e downloader vêm da Infrastructure
        services.AddScoped<ICollectionService, CollectionService>();

        return services;
    }
}
