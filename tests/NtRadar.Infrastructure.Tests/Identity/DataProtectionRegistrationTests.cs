using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NtRadar.Infrastructure.Identity;

namespace NtRadar.Infrastructure.Tests.Identity;

// T-604: Data Protection com nome de aplicação fixo e chaves em diretório configurável (volume do Docker)
public sealed class DataProtectionRegistrationTests : IDisposable
{
    private readonly string _keysPath = Path.Combine(Path.GetTempPath(), "ntradar-dp-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_keysPath))
        {
            Directory.Delete(_keysPath, recursive: true);
        }
    }

    private static ServiceProvider Build(Dictionary<string, string?> values)
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddInfrastructure(configuration);
        return services.BuildServiceProvider();
    }

    [Fact]
    public void ApplicationName_DefaultsToNtRadar()
    {
        using ServiceProvider provider = Build([]);

        Assert.Equal("NtRadar", provider.GetRequiredService<IOptions<DataProtectionOptions>>().Value.ApplicationDiscriminator);
    }

    [Fact]
    public void ApplicationName_CanBeConfigured()
    {
        using ServiceProvider provider = Build(new() { ["DataProtection:ApplicationName"] = "OutroNome" });

        Assert.Equal("OutroNome", provider.GetRequiredService<IOptions<DataProtectionOptions>>().Value.ApplicationDiscriminator);
    }

    [Fact]
    public void KeysPath_WhenSet_PersistsKeysToFileSystem()
    {
        using ServiceProvider provider = Build(new() { ["DataProtection:KeysPath"] = _keysPath });

        KeyManagementOptions options = provider.GetRequiredService<IOptions<KeyManagementOptions>>().Value;

        Assert.NotNull(options.XmlRepository);
        // Gerar uma chave grava o XML no diretório configurado
        IDataProtector protector = provider.GetRequiredService<IDataProtectionProvider>().CreateProtector("teste");
        Assert.Equal("segredo", protector.Unprotect(protector.Protect("segredo")));
        Assert.NotEmpty(Directory.GetFiles(_keysPath, "key-*.xml"));
    }

    [Fact]
    public void KeysPath_WhenNotSet_DoesNotConfigureARepository()
    {
        using ServiceProvider provider = Build([]);

        Assert.Null(provider.GetRequiredService<IOptions<KeyManagementOptions>>().Value.XmlRepository);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void KeysPath_WhenEmpty_DoesNotConfigureARepository(string keysPath)
    {
        using ServiceProvider provider = Build(new() { ["DataProtection:KeysPath"] = keysPath });

        Assert.Null(provider.GetRequiredService<IOptions<KeyManagementOptions>>().Value.XmlRepository);
    }
}
