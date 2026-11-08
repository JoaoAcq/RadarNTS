using NtRadar.Infrastructure.Persistence.Seed;

namespace NtRadar.Web.Hosting;

// Seed de dados fictícios de desenvolvimento (T-407, F-04) ao subir a Web.
// Só roda em Development, com ConnectionStrings:Default configurada e DevelopmentSeed:Enabled diferente de false
// (padrão ligado). Banco fora do ar ou sem migrations não impede a aplicação de subir: vira um aviso no log
public static class DevelopmentSeeding
{
    public const string EnabledKey = "DevelopmentSeed:Enabled";

    public static bool ShouldSeed(IHostEnvironment environment, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(configuration);

        return environment.IsDevelopment()
            && configuration.GetValue(EnabledKey, true)
            && !string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default"));
    }

    public static async Task SeedDevelopmentDataIfEnabledAsync(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        if (!ShouldSeed(app.Environment, app.Configuration))
        {
            return;
        }

        ILogger logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("NtRadar.Web.DevelopmentSeeding");

        try
        {
            int inserted = await app.Services.SeedDevelopmentDataAsync();
            logger.LogInformation("Seed de desenvolvimento: {Inserted} NTs de exemplo inseridas", inserted);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Banco fora do ar ou sem migrations (dotnet ef database update): a aplicação sobe mesmo assim
            logger.LogWarning(exception, "Seed de desenvolvimento ignorado: banco indisponível ou sem migrations aplicadas");
        }
    }
}
