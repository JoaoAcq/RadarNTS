namespace NtRadar.Application.Features.Analysis;

// Caso de uso da análise por IA (T-303); abstração para o Worker poder ser testado sem a persistência
public interface IAnalysisService
{
    // Falhas de uma versão ficam no resumo; só o cancelamento do chamador é propagado
    Task<AnalysisRunSummary> AnalyzePendingAsync(AnalysisRunOptions options, CancellationToken cancellationToken = default);
}
