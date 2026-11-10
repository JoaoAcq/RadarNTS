using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Infrastructure.Ai;
using NtRadar.Infrastructure.Identity;
using NtRadar.Infrastructure.Pdf;
using NtRadar.Infrastructure.Persistence;
using NtRadar.Infrastructure.Scrapers.Cte;
using NtRadar.Infrastructure.Scrapers.Mdfe;
using NtRadar.Infrastructure.Scrapers.Nfse;
using NtRadar.Infrastructure.Scrapers.Nfe;

namespace NtRadar.Infrastructure;

public static class DependencyInjection
{
    // Registra persistência, Identity, scrapers e provedor de IA
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Persistência: PostgreSQL via EF Core (não conecta no startup)
        services.AddPersistence(configuration);

        // Data Protection (T-604): nome da aplicação e local persistente das chaves (cookies e tokens do Identity)
        services.AddNtRadarDataProtection(configuration);

        // Usuários: ASP.NET Core Identity sobre o mesmo DbContext (cookies e páginas ficam na Web)
        services.AddIdentityPersistence();

        // Scrapers: um por fonte, isolados entre si
        services.AddNfePortalScraper(configuration);
        services.AddCtePortalScraper(configuration);
        services.AddMdfePortalScraper(configuration);
        services.AddNfsePortalScraper(configuration);

        // Download do PDF das Notas Técnicas (hash SHA-256 calculado na Application)
        services.AddPdfDownloader();

        // Extração do texto do PDF por página (PdfPig), entrada da análise por IA
        services.AddPdfTextExtractor();

        // Análise por IA (D-01: Gemini); sem chave a aplicação sobe e a análise falha só quando usada
        services.AddNoteAnalyzer(configuration);

        return services;
    }
}
