using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace NtRadar.Infrastructure.Identity;

public static class DataProtectionServiceCollectionExtensions
{
    public const string ApplicationNameKey = "DataProtection:ApplicationName";

    public const string KeysPathKey = "DataProtection:KeysPath";

    public const string DefaultApplicationName = "NtRadar";

    // Data Protection (T-604): nome de aplicação fixo (cookies e tokens valem entre réplicas e rebuilds da imagem)
    // e, quando DataProtection:KeysPath está definido, chaves persistidas nesse diretório (volume montado no Docker).
    // Sem KeysPath mantém o padrão do framework (dev local: perfil do usuário)
    public static IServiceCollection AddNtRadarDataProtection(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        IDataProtectionBuilder builder = services.AddDataProtection();

        string applicationName = configuration[ApplicationNameKey] is { Length: > 0 } configured
            ? configured
            : DefaultApplicationName;
        builder.SetApplicationName(applicationName);

        string? keysPath = configuration[KeysPathKey];
        if (!string.IsNullOrWhiteSpace(keysPath))
        {
            builder.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
        }

        return services;
    }
}
