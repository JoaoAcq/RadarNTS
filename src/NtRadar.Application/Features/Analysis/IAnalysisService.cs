namespace NtRadar.Application.Features.Analysis;

// Caso de uso da análise por IA (T-303); abstração para o Worker poder ser testado sem a persistência
public interface IAnalysisService
{
    // Falhas de uma versão ficam no resumo; só o cancelamento do chamador é propagado
    Task<AnalysisRunSummary> AnalyzePendingAsync(AnalysisRunOptions options, CancellationToken cancellationToken = default);

    // Só devolve a Pending (ou Failed, com as tentativas esgotadas) as análises presas em InProgress, sem chamar a IA;
    // o resumo traz apenas Recovered e Failed. Falha de gravação é registrada no log (nova tentativa na próxima execução)
    Task<AnalysisRunSummary> RecoverStuckAsync(AnalysisRunOptions options, CancellationToken cancellationToken = default);
}
