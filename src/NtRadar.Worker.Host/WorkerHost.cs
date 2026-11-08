using NtRadar.Application;
using NtRadar.Infrastructure;
using NtRadar.Worker;

namespace NtRadar.Worker.Host;

public static class WorkerHost
{
    // Registro de serviços do host do Worker: mesmas camadas e mesmas chaves de configuração da Web
    // (ConnectionStrings:Default, Collector:*, Analyzer:*, NoteAnalyzer:*)
    public static HostApplicationBuilder Configure(HostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(builder.Configuration);
        builder.Services.AddWorker();

        return builder;
    }
}
