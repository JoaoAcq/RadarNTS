using NtRadar.Application.Features.Collection;

namespace NtRadar.Infrastructure.Persistence.Entities;

// Linha da tabela collection_run (T-407): uma por execução da coleta. Dado operacional, não entidade do domínio:
// a Application conhece só o CollectionRunRecord, convertido aqui. Instantes em UTC (timestamptz)
public sealed class CollectionRunEntity
{
    public Guid Id { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset FinishedAt { get; set; }

    public CollectionRunOutcome Outcome { get; set; }

    public bool FullSweep { get; set; }

    public int Sources { get; set; }

    public int FailedSources { get; set; }

    public int NewNotes { get; set; }

    public int NewVersions { get; set; }

    public int Revised { get; set; }

    public int Failures { get; set; }

    public static CollectionRunEntity From(CollectionRunRecord run)
    {
        ArgumentNullException.ThrowIfNull(run);

        return new CollectionRunEntity
        {
            Id = run.Id,
            StartedAt = run.StartedAt.ToUniversalTime(),
            FinishedAt = run.FinishedAt.ToUniversalTime(),
            Outcome = run.Outcome,
            FullSweep = run.FullSweep,
            Sources = run.Sources,
            FailedSources = run.FailedSources,
            NewNotes = run.NewNotes,
            NewVersions = run.NewVersions,
            Revised = run.Revised,
            Failures = run.Failures,
        };
    }

    public CollectionRunRecord ToRecord()
    {
        return new CollectionRunRecord(Id, StartedAt, FinishedAt, Outcome, FullSweep, Sources, FailedSources, NewNotes, NewVersions, Revised, Failures);
    }
}
