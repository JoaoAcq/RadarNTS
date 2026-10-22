using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.Collection;

namespace NtRadar.Infrastructure.Pdf;

public static class PdfDownloaderServiceCollectionExtensions
{
    // Registra o downloader de PDF como cliente tipado (IHttpClientFactory) com cookies e timeout
    public static IServiceCollection AddPdfDownloader(this IServiceCollection services)
    {
        services.AddHttpClient<IPdfDownloader, HttpPdfDownloader>(client =>
            {
                client.Timeout = HttpPdfDownloader.DefaultTimeout;
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; RadarNTS/1.0)");
                client.DefaultRequestHeaders.Accept.ParseAdd("application/pdf,application/octet-stream;q=0.9,*/*;q=0.1");
            })
            .ConfigurePrimaryHttpMessageHandler(HttpPdfDownloader.CreatePrimaryHandler);

        return services;
    }
}
