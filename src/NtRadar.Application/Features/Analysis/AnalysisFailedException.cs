namespace NtRadar.Application.Features.Analysis;

// Falha esperada da análise por IA; a mensagem é em português e nunca contém a chave do provedor
public sealed class AnalysisFailedException(
    string message,
    AnalysisFailureReason reason,
    Exception? innerException = null,
    TimeSpan? retryAfter = null)
    : Exception(message, innerException)
{
    public AnalysisFailureReason Reason { get; } = reason;

    // Tempo sugerido pelo provedor antes de tentar de novo (cabeçalho Retry-After), quando informado
    public TimeSpan? RetryAfter { get; } = retryAfter;

    // Transitória: a mesma requisição pode dar certo mais tarde, então a versão não deve ser marcada como falha definitiva
    public bool IsTransient => Reason is AnalysisFailureReason.RateLimited or AnalysisFailureReason.ProviderUnavailable;
}
