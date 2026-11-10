namespace NtRadar.Infrastructure.Ai;

// Configuração da seção "NoteAnalyzer". A chave nunca vai para o appsettings:
// em desenvolvimento use user-secrets (NoteAnalyzer:ApiKey); no Docker, a variável de ambiente NoteAnalyzer__ApiKey
public sealed class NoteAnalyzerOptions
{
    public const string SectionName = "NoteAnalyzer";

    public const string GeminiProvider = "Gemini";

    // Modelo padrão da camada gratuita do Gemini; nomes de modelo mudam com frequência, confira a lista atual
    // em https://ai.google.dev/gemini-api/docs/models e ajuste NoteAnalyzer:Model se este tiver sido descontinuado
    public const string DefaultModel = "gemini-3.5-flash";

    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(120);

    public static readonly Uri DefaultEndpoint = new("https://generativelanguage.googleapis.com/v1beta/");

    // Provedor de IA; por enquanto só "Gemini" (D-01)
    public string Provider { get; set; } = GeminiProvider;

    // Chave da API (cabeçalho x-goog-api-key); ausente = analisador desativado, a aplicação sobe normalmente
    public string? ApiKey { get; set; }

    // Nome do modelo, com ou sem o prefixo "models/"
    public string Model { get; set; } = DefaultModel;

    // Tempo máximo de cada chamada ao provedor (a resposta de uma NT longa pode levar dezenas de segundos)
    public TimeSpan Timeout { get; set; } = DefaultTimeout;

    // Limite de caracteres do texto do PDF enviado no prompt (~4 caracteres por token em português: 120 mil ≈ 30 mil tokens),
    // folgado para a maioria das NTs e abaixo dos limites por minuto da camada gratuita.
    // Acima dele entram só as páginas inteiras que couberem e o prompt avisa a IA do corte (NoteAnalysisPrompt)
    public int MaxInputCharacters { get; set; } = 120_000;

    // Temperatura baixa: extração de fatos e datas, não texto criativo
    public double Temperature { get; set; } = 0.2;

    // Endereço base da API REST do Gemini (só muda em testes ou proxy)
    public Uri Endpoint { get; set; } = DefaultEndpoint;
}
