namespace NtRadar.Application.Features.Analysis;

// Motivo da falha da análise; RateLimited e ProviderUnavailable são transitórios (vale tentar na próxima execução)
public enum AnalysisFailureReason
{
    // Resposta da IA não é o JSON esperado (malformado, cortado, sem campos obrigatórios)
    InvalidOutput = 1,

    // O provedor bloqueou o prompt ou a resposta (filtros de segurança)
    ContentBlocked = 2,

    // Limite de requisições/tokens do provedor (HTTP 429; comum na camada gratuita)
    RateLimited = 3,

    // Provedor fora do ar, erro 5xx ou tempo esgotado
    ProviderUnavailable = 4,

    // Provedor recusou a requisição (4xx: chave inválida, modelo inexistente, requisição inválida)
    ProviderRejected = 5,

    // Analisador sem configuração (chave ausente ou provedor desconhecido)
    NotConfigured = 6,

    // Entrada sem o que analisar (ex.: PDF digitalizado sem camada de texto)
    UnusableInput = 7
}
