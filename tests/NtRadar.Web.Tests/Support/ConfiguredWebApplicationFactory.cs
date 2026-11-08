using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using NtRadar.Web.Hosting;

namespace NtRadar.Web.Tests.Support;

// Sobe a Web SEM remover o CollectionWorker (ao contrário da RadarWebApplicationFactory), para testar
// o registro condicional do worker (Worker:RunInWeb) e as opções de hospedagem do Docker (T-604).
// Nunca usa banco nem rede: connection string vazia, coleta e seed desligados
public sealed class ConfiguredWebApplicationFactory(IReadOnlyDictionary<string, string?>? settings = null)
    : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Collector:Enabled", "false");
        builder.UseSetting(DevelopmentSeeding.EnabledKey, "false");
        builder.UseSetting("ConnectionStrings:Default", "");
        builder.UseSetting("NoteAnalyzer:ApiKey", "");

        foreach (KeyValuePair<string, string?> setting in settings ?? new Dictionary<string, string?>())
        {
            builder.UseSetting(setting.Key, setting.Value);
        }
    }
}
