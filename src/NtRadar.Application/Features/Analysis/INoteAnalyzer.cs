namespace NtRadar.Application.Features.Analysis;

// Contrato da análise por IA de uma versão de NT (D-01: Google Gemini na Infrastructure).
// A Application não conhece o provedor: o prompt (NoteAnalysisPrompt) e a validação da saída
// (NoteAnalysisResponseParser) ficam aqui; o provedor só transporta o texto e devolve o JSON.
// Falhas esperadas viram AnalysisFailedException (Reason/IsTransient dizem se vale tentar de novo);
// o cancelamento do chamador segue como OperationCanceledException.
public interface INoteAnalyzer
{
    Task<NoteAnalysisResult> AnalyzeAsync(NoteAnalysisRequest request, CancellationToken cancellationToken);
}
