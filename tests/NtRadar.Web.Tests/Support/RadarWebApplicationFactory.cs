using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NtRadar.Web.Hosting;
using NtRadar.Worker.Collection;

namespace NtRadar.Web.Tests.Support;

// Base de todas as factories dos testes da Web: os testes nunca dependem de rede nem do banco de dev.
// A factory roda em Development e carrega os user-secrets da Web; se houver ConnectionStrings:Default, a coleta
// ligaria sozinha (portal real + banco de dev). Por isso força Collector:Enabled=false (configuração em memória,
// adicionada por último, vence os user-secrets) e ainda remove o CollectionWorker dos hosted services.
// Factories derivadas devem chamar base.ConfigureWebHost(builder).
public class RadarWebApplicationFactory : WebApplicationFactory<Program>
{
    private const string CollectorEnabledKey = CollectorOptions.SectionName + ":Enabled";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting(CollectorEnabledKey, "false");

        // O seed de desenvolvimento também fica desligado: os testes não têm banco real
        builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                [CollectorEnabledKey] = "false",
                [DevelopmentSeeding.EnabledKey] = "false",
                // Neutraliza os segredos da máquina de dev (user-secrets): os testes nunca usam o banco nem a IA reais
                ["ConnectionStrings:Default"] = "",
                ["NoteAnalyzer:ApiKey"] = "",
            }));

        builder.ConfigureTestServices(services =>
        {
            // Segurança extra: mesmo que a configuração mude, o worker de coleta não sobe nos testes
            List<ServiceDescriptor> collectionWorkers = services
                .Where(descriptor => descriptor.ServiceType == typeof(IHostedService) && IsCollectionWorker(descriptor))
                .ToList();

            foreach (ServiceDescriptor descriptor in collectionWorkers)
            {
                services.Remove(descriptor);
            }
        });
    }

    private static bool IsCollectionWorker(ServiceDescriptor descriptor) =>
        descriptor.IsKeyedService
            ? descriptor.KeyedImplementationType == typeof(CollectionWorker)
            : descriptor.ImplementationType == typeof(CollectionWorker)
              || descriptor.ImplementationInstance is CollectionWorker
              || (descriptor.ImplementationFactory?.Method.ReturnType == typeof(CollectionWorker));
}
