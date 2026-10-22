using NtRadar.Application.Features.Analysis;

namespace NtRadar.Infrastructure.Ai;

// Analisador usado quando falta configuração (chave ausente ou provedor desconhecido):
// a Web e o Worker sobem e resolvem o INoteAnalyzer normalmente; o erro, com a orientação, só aparece ao analisar
public sealed class UnconfiguredNoteAnalyzer(string reason) : INoteAnalyzer
{
    public string Reason { get; } = reason;

    // A falha vem na Task (como num método async), não como exceção síncrona da chamada
    public Task<NoteAnalysisResult> AnalyzeAsync(NoteAnalysisRequest request, CancellationToken cancellationToken)
    {
        return Task.FromException<NoteAnalysisResult>(new AnalysisFailedException(Reason, AnalysisFailureReason.NotConfigured));
    }
}
