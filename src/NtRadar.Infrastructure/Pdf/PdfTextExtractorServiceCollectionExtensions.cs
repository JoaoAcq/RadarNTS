using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.Analysis;

namespace NtRadar.Infrastructure.Pdf;

public static class PdfTextExtractorServiceCollectionExtensions
{
    // Registra o extrator de texto de PDF (PdfPig); sem estado, então singleton com o limite padrão de páginas
    public static IServiceCollection AddPdfTextExtractor(this IServiceCollection services)
    {
        services.AddSingleton<IPdfTextExtractor, PdfPigTextExtractor>();

        return services;
    }
}
