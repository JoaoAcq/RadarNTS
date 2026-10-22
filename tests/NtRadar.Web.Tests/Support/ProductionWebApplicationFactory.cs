using Microsoft.AspNetCore.Hosting;

namespace NtRadar.Web.Tests.Support;

// Sobe a Web em Production (ex.: para garantir que páginas só de Development não existem lá)
// A base continua desligando a coleta
public sealed class ProductionWebApplicationFactory : RadarWebApplicationFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseEnvironment("Production");
    }
}
