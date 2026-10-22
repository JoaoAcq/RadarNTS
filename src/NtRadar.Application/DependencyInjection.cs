using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NtRadar.Application.Features.Analysis;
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

        // Análise por IA (T-303): o Worker cria um escopo por execução; analisador, PDF e repositórios vêm da Infrastructure
        services.AddScoped<IAnalysisService, AnalysisService>();

        // Revisão humana da análise (T-304): promover marco não verificado, concluir revisão, recolocar Failed na fila
        services.AddScoped<AnalysisReviewService>();
        services.TryAddSingleton(TimeProvider.System);

        return services;
    }
}
