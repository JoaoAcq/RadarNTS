using NtRadar.Application.Features.Collection;

namespace NtRadar.Application.Features.Analysis;

// Parâmetros de uma execução da análise (T-303)
// MaxVersions: quantas versões no máximo por execução (respeita a cota da camada gratuita do provedor de IA)
// StuckAfter: análise em InProgress há mais tempo que isso é considerada presa (processo caiu) e volta a Pending
public sealed record AnalysisRunOptions(int MaxVersions, TimeSpan StuckAfter)
{
    public const int DefaultMaxAttempts = 3;

    // Tempo máximo para baixar o PDF da versão
    public TimeSpan PdfTimeout { get; init; } = CollectionRunOptions.DefaultPdfTimeout;

    // Tentativas (NoteVersion.AnalysisAttempts) a partir das quais uma falha transitória ou uma análise presa vira Failed
    // (limite do provedor, analisador sem configuração e cancelamento não contam como tentativa)
    public int MaxAttempts { get; init; } = DefaultMaxAttempts;
}
