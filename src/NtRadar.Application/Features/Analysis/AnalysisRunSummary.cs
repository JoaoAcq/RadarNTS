namespace NtRadar.Application.Features.Analysis;

// Resumo de uma execução da análise (T-303)
// Recovered: análises presas em InProgress devolvidas a Pending; Completed/Failed: versões concluídas/que falharam
// de vez; Retried: versões devolvidas a Pending por falha transitória (tentadas de novo na próxima execução);
// MilestonesCreated: marcos gravados; MilestonesUnverified: marcos da IA cujo trecho de origem não foi achado no PDF
// (não viram Milestone, ficam em unverifiedMilestones da análise para revisão humana, T-304);
// RetryAfter: espera sugerida pelo provedor quando StopReason = RateLimited (pode faltar)
public sealed record AnalysisRunSummary(
    int Recovered,
    int Completed,
    int Failed,
    int Retried,
    int MilestonesCreated,
    int MilestonesUnverified,
    AnalysisRunStopReason StopReason,
    TimeSpan? RetryAfter);
