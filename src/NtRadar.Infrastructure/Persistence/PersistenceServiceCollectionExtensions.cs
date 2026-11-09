using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Interfaces;
using NtRadar.Infrastructure.Persistence.Repositories;

namespace NtRadar.Infrastructure.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    public const string ConnectionStringName = "Default";

    // Registra o NtRadarDbContext com a connection string "ConnectionStrings:Default"
    // (user-secrets em dev, variável de ambiente ConnectionStrings__Default no Docker; sem valor padrão)
    // As opções só são montadas quando o contexto é resolvido: a aplicação sobe sem banco e nada conecta no startup
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<NtRadarDbContext>(options =>
        {
            string connectionString = configuration.GetConnectionString(ConnectionStringName)
                ?? throw new InvalidOperationException(
                    $"A connection string 'ConnectionStrings:{ConnectionStringName}' não foi configurada (use user-secrets em dev ou a variável de ambiente ConnectionStrings__{ConnectionStringName}).");

            options.UseNpgsql(connectionString);
        });

        // Contratos da Application (T-104): scoped, compartilhando o DbContext do escopo (circuito do Blazor)
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<ITechnicalNoteRepository, TechnicalNoteRepository>();
        services.AddScoped<INoteVersionRepository, NoteVersionRepository>();
        services.AddScoped<IMilestoneRepository, MilestoneRepository>();
        services.AddScoped<IAnalysisRepository, AnalysisRepository>();
        services.AddScoped<ITrackingRepository, TrackingRepository>();
        services.AddScoped<IUserCategoryRepository, UserCategoryRepository>();
        services.AddScoped<INoteCleanupRepository, NoteCleanupRepository>();
        services.AddScoped<IDuplicateNotesRepository, DuplicateNotesRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // T-407: lado de leitura das telas (sem rastreamento) e execuções da coleta
        services.AddScoped<INoteReadRepository, NoteReadRepository>();
        services.AddScoped<ICollectionRunRepository, CollectionRunRepository>();

        return services;
    }
}
