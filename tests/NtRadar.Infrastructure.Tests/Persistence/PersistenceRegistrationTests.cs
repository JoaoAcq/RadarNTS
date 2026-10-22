using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Infrastructure.Persistence;

namespace NtRadar.Infrastructure.Tests.Persistence;

// Registro do DbContext no AddInfrastructure: nada conecta no banco ao montar os serviços
public sealed class PersistenceRegistrationTests
{
    [Fact]
    public void AddInfrastructure_RegistersDbContextWithDefaultConnectionString()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=localhost;Database=ntradar_registration_tests",
            })
            .Build();

        using ServiceProvider provider = new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();

        NtRadarDbContext context = scope.ServiceProvider.GetRequiredService<NtRadarDbContext>();

        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", context.Database.ProviderName);
        Assert.Equal("Host=localhost;Database=ntradar_registration_tests", context.Database.GetConnectionString());
    }

    [Fact]
    public void AddInfrastructure_WithoutConnectionString_DoesNotFailUntilTheContextIsUsed()
    {
        IConfiguration configuration = new ConfigurationBuilder().Build();

        // Montar o container não exige connection string (o smoke test da Web sobe sem banco)
        using ServiceProvider provider = new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => scope.ServiceProvider.GetRequiredService<NtRadarDbContext>().Database.ProviderName);

        Assert.Contains("ConnectionStrings:Default", exception.Message);
    }
}
