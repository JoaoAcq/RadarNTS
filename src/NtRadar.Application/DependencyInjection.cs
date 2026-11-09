using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NtRadar.Application.Features.Analysis;
using NtRadar.Application.Features.Categories;
using NtRadar.Application.Features.Collection;
using NtRadar.Application.Features.Maintenance;
using NtRadar.Application.Features.PersonalTracking;
using NtRadar.Application.Features.Preferences;
using NtRadar.Application.Features.Radar;
using NtRadar.Application.Features.TechnicalNotes;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Application.Features.Timeline;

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

        // Acompanhamento pessoal (T-501): estado da NT para o usuário logado
        services.AddScoped<TrackingService>();

        // Categorias acompanhadas do Perfil (T-503): padrão do Cronograma
        services.AddScoped<CategoryPreferenceService>();

        // Manutenção (T-206): limpeza de NTs não vigentes, disparada pelo comando --maintenance:cleanup-non-current-notes da Web
        services.AddScoped<NonCurrentNotesCleanupService>();

        // Manutenção (T-703): junção de versões/NTs duplicadas, disparada pelo comando --maintenance:merge-duplicate-notes da Web
        services.AddScoped<DuplicateNotesMergeService>();

        // Consultas das telas (T-407): só leitura, sobre o INoteReadRepository da Infrastructure
        services.AddScoped<ITechnicalNoteQueryService, TechnicalNoteQueryService>();
        services.AddScoped<IRadarQueryService, RadarQueryService>();
        services.AddScoped<ITimelineQueryService, TimelineQueryService>();

        // Situação da coleta (T-407): o Worker grava cada execução, a barra superior lê a última
        services.AddScoped<ICollectionStatusService, CollectionStatusService>();
        services.TryAddSingleton(TimeProvider.System);

        return services;
    }
}
