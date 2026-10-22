using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NtRadar.Application.Features.Analysis;
using NtRadar.Infrastructure.Ai.Gemini;

namespace NtRadar.Infrastructure.Ai;

public static class NoteAnalyzerServiceCollectionExtensions
{
    // Registra o INoteAnalyzer conforme a seção "NoteAnalyzer". Nada é validado no startup:
    // sem chave (ou com provedor desconhecido) o INoteAnalyzer resolvido é um UnconfiguredNoteAnalyzer,
    // que só falha, com mensagem explicando o que configurar, quando alguém tenta analisar
    public static IServiceCollection AddNoteAnalyzer(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<NoteAnalyzerOptions>().Bind(configuration.GetSection(NoteAnalyzerOptions.SectionName));

        // Cliente tipado (IHttpClientFactory); o timeout vem da configuração
        services.AddHttpClient<GeminiNoteAnalyzer>((provider, client) =>
        {
            var timeout = provider.GetRequiredService<IOptions<NoteAnalyzerOptions>>().Value.Timeout;
            client.Timeout = timeout > TimeSpan.Zero ? timeout : NoteAnalyzerOptions.DefaultTimeout;
        });

        services.AddTransient<INoteAnalyzer>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<NoteAnalyzerOptions>>().Value;

            if (!string.Equals(options.Provider?.Trim(), NoteAnalyzerOptions.GeminiProvider, StringComparison.OrdinalIgnoreCase))
            {
                return new UnconfiguredNoteAnalyzer(
                    $"Provedor de IA \"{options.Provider}\" desconhecido em NoteAnalyzer:Provider; o único suportado é \"{NoteAnalyzerOptions.GeminiProvider}\".");
            }

            if (string.IsNullOrWhiteSpace(options.ApiKey))
            {
                return new UnconfiguredNoteAnalyzer(
                    "A chave do provedor de IA não está configurada (NoteAnalyzer:ApiKey). Em desenvolvimento: "
                    + "dotnet user-secrets --project src/NtRadar.Web set \"NoteAnalyzer:ApiKey\" \"<sua-chave>\"; "
                    + "no Docker, a variável de ambiente NoteAnalyzer__ApiKey.");
            }

            return provider.GetRequiredService<GeminiNoteAnalyzer>();
        });

        return services;
    }
}
