namespace NtRadar.Application.Features.Collection;

// Registro de uma execução da coleta (T-407), gravado pelo Worker depois de cada execução e lido pela barra superior
// (CollectionStatus). Só contagens e o resultado: mensagens de erro ficam no log (podem ter detalhes internos).
// Instantes em UTC. Não é entidade do domínio: é dado operacional, guardado pela Infrastructure (tabela collection_run)
public sealed record CollectionRunRecord(
    Guid Id,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    CollectionRunOutcome Outcome,
    bool FullSweep,
    int Sources,
    int FailedSources,
    int NewNotes,
    int NewVersions,
    int Revised,
    int Failures)
{
    // Execução que terminou com resumo: o resultado sai das fontes (nenhuma fonte também conta como sucesso)
    public static CollectionRunRecord FromSummary(DateTimeOffset startedAt, DateTimeOffset finishedAt, bool fullSweep, CollectionSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);

        int failedSources = summary.Sources.Count(source => !source.Succeeded);
        CollectionRunOutcome outcome = failedSources == 0
            ? CollectionRunOutcome.Succeeded
            : failedSources == summary.Sources.Count ? CollectionRunOutcome.Failed : CollectionRunOutcome.PartiallySucceeded;

        return new CollectionRunRecord(
            Guid.CreateVersion7(),
            startedAt.ToUniversalTime(),
            finishedAt.ToUniversalTime(),
            outcome,
            fullSweep,
            summary.Sources.Count,
            failedSources,
            summary.Sources.Sum(source => source.NewNotes),
            summary.Sources.Sum(source => source.NewVersions),
            summary.Sources.Sum(source => source.Revised),
            summary.Sources.Sum(source => source.Failures));
    }

    // Execução que lançou exceção (ex.: banco fora do ar): sem contagens
    public static CollectionRunRecord FromFailure(DateTimeOffset startedAt, DateTimeOffset finishedAt, bool fullSweep)
    {
        return new CollectionRunRecord(
            Guid.CreateVersion7(),
            startedAt.ToUniversalTime(),
            finishedAt.ToUniversalTime(),
            CollectionRunOutcome.Failed,
            fullSweep,
            0,
            0,
            0,
            0,
            0,
            0);
    }
}
