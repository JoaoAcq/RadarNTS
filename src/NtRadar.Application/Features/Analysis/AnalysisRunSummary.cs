namespace NtRadar.Application.Features.Analysis;

// Resumo de uma execução da análise (T-303)
// Recovered: análises presas em InProgress devolvidas a Pending; Completed/Failed: versões concluídas/que falharam
// de vez; Retried: versões devolvidas a Pending por falha transitória (tentadas de novo na próxima execução);
// MilestonesCreated: marcos gravados; MilestonesDiscarded: marcos da IA cujo trecho de origem não foi achado no PDF;
// RetryAfter: espera sugerida pelo provedor quando StopReason = RateLimited (pode faltar)
public sealed record AnalysisRunSummary(
    int Recovered,
    int Completed,
    int Failed,
    int Retried,
    int MilestonesCreated,
    int MilestonesDiscarded,
    AnalysisRunStopReason StopReason,
    TimeSpan? RetryAfter);
