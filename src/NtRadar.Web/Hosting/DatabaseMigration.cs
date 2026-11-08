using Microsoft.EntityFrameworkCore;
using NtRadar.Infrastructure.Persistence;

namespace NtRadar.Web.Hosting;

// Migrations no startup (T-604): opt-in, usado só pelo Docker Compose (Database:MigrateOnStartup=true no serviço web).
// Desligado por padrão: em dev as migrations são aplicadas à mão (dotnet ef database update).
// O Worker em container espera a Web ficar saudável (/health só responde depois daqui), então o banco já está migrado.
// Falha propaga: o container não sobe com o banco desatualizado e o Compose o reinicia
public static class DatabaseMigration
{
    public const string MigrateOnStartupKey = "Database:MigrateOnStartup";

    public static bool ShouldMigrate(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        // Vazio ou inválido conta como desligado (variável de ambiente em branco no .env)
        return bool.TryParse(configuration[MigrateOnStartupKey], out bool enabled) && enabled;
    }

    public static async Task MigrateIfEnabledAsync(IServiceProvider services, IConfiguration configuration, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (!ShouldMigrate(configuration))
        {
            return;
        }

        ILogger logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("NtRadar.Web.DatabaseMigration");
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        NtRadarDbContext context = scope.ServiceProvider.GetRequiredService<NtRadarDbContext>();

        logger.LogInformation("Aplicando migrations pendentes (Database:MigrateOnStartup)");
        await context.Database.MigrateAsync(cancellationToken);
        logger.LogInformation("Migrations aplicadas");
    }
}
