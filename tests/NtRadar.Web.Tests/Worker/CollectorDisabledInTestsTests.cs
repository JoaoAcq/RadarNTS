using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NtRadar.Web.Tests.Support;
using NtRadar.Worker.Collection;

namespace NtRadar.Web.Tests.Worker;

// Garante que os testes da Web nunca sobem a coleta real (portal e banco de dev), mesmo numa máquina
// em que os user-secrets da Web têm ConnectionStrings:Default (que liga a coleta automaticamente)
public class CollectorDisabledInTestsTests(CollectorDisabledInTestsTests.ConnectionStringFactory factory)
    : IClassFixture<CollectorDisabledInTestsTests.ConnectionStringFactory>
{
    [Fact]
    public void CollectorOptions_WithConnectionStringConfigured_IsDisabled()
    {
        CollectorOptions options = factory.Services.GetRequiredService<IOptions<CollectorOptions>>().Value;

        Assert.False(options.Enabled);
    }

    [Fact]
    public void HostedServices_WithConnectionStringConfigured_DoNotIncludeCollectionWorker()
    {
        IEnumerable<IHostedService> hostedServices = factory.Services.GetServices<IHostedService>();

        Assert.DoesNotContain(hostedServices, service => service is CollectionWorker);
    }

    [Fact]
    public void Configuration_ExposesTheSimulatedConnectionString()
    {
        // Sanidade: o cenário realmente tem ConnectionStrings:Default (senão o teste acima passaria à toa)
        IConfiguration configuration = factory.Services.GetRequiredService<IConfiguration>();

        Assert.False(string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")));
    }

    // Simula a máquina de dev: connection string configurada (nunca usada; nenhum teste abre conexão)
    public sealed class ConnectionStringFactory : RadarWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            // A base vem primeiro: ela zera a connection string dos user-secrets, e esta fonte (adicionada depois) vence
            base.ConfigureWebHost(builder);

            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = "Host=localhost;Port=1;Database=radar_tests_never_used",
                }));
        }
    }
}
