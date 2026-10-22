using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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

        return services;
    }
}
