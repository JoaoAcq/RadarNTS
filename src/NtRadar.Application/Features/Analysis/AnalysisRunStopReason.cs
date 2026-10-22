namespace NtRadar.Application.Features.Analysis;

// Por que a execução da análise parou antes de passar por todas as versões selecionadas
public enum AnalysisRunStopReason
{
    // Passou por todas (ou não havia nada a analisar)
    None = 0,

    // Limite do provedor (HTTP 429): as próximas chamadas também falhariam; o chamador espera RetryAfter
    RateLimited = 1,

    // Analisador sem configuração (sem chave): nenhuma versão é alterada
    NotConfigured = 2
}
