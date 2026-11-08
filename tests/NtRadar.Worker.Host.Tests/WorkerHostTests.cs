using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NtRadar.Application.Features.Collection;
using NtRadar.Worker.Collection;
using NtRadar.Worker.Host;

namespace NtRadar.Worker.Host.Tests;

// T-604: o host do Worker monta o container de serviços e registra o CollectionWorker, sem banco nem rede
public class WorkerHostTests
{
    private static IHost Build(bool validate = true, Dictionary<string, string?>? settings = null)
    {
        HostApplicationBuilder builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            DisableDefaults = true,
        });
        builder.Configuration.AddInMemoryCollection(settings ?? new Dictionary<string, string?>
        {
            // Nunca conecta: o DbContext só é montado quando resolvido
            ["ConnectionStrings:Default"] = "Host=localhost;Port=1;Database=ntradar_worker_host_tests",
        });
        builder.Services.AddLogging();
        builder.ConfigureContainer(new DefaultServiceProviderFactory(
            new ServiceProviderOptions { ValidateOnBuild = validate, ValidateScopes = validate }));

        WorkerHost.Configure(builder);

        return builder.Build();
    }

    [Fact]
    public void Host_BuildsWithContainerValidation()
    {
        using IHost host = Build();

        Assert.NotNull(host.Services);
    }

    [Fact]
    public void Host_RegistersTheCollectionWorker()
    {
        using IHost host = Build();

        Assert.Contains(host.Services.GetServices<IHostedService>(), service => service is CollectionWorker);
    }

    [Fact]
    public void Host_ResolvesTheCollectionServiceInAScope()
    {
        using IHost host = Build();
        using IServiceScope scope = host.Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ICollectionService>());
    }

    [Fact]
    public void CollectorOptions_WithConnectionString_AreEnabled()
    {
        using IHost host = Build();

        Assert.True(host.Services.GetRequiredService<IOptions<CollectorOptions>>().Value.Enabled);
    }

    [Fact]
    public void CollectorOptions_WithoutConnectionString_AreDisabled()
    {
        using IHost host = Build(settings: new Dictionary<string, string?>());

        Assert.False(host.Services.GetRequiredService<IOptions<CollectorOptions>>().Value.Enabled);
    }

    [Fact]
    public void CollectorOptions_WithBlankEnabledFromEnvironment_FallsBackToConnectionStringRule()
    {
        // Como no .env.example: "Collector__Enabled=" em branco não pode quebrar o bind nem forçar valor
        using IHost host = Build(settings: new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = "Host=localhost;Port=1;Database=x",
            ["Collector:Enabled"] = "",
            ["Analyzer:Enabled"] = "",
        });

        Assert.True(host.Services.GetRequiredService<IOptions<CollectorOptions>>().Value.Enabled);
    }
}
