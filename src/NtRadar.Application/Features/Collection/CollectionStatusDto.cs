namespace NtRadar.Application.Features.Collection;

// Barra superior (CollectionStatus): a última execução da coleta (null se nunca rodou) e quando a coleta terminou com
// sucesso pela última vez (null se nunca)
public sealed record CollectionStatusDto(CollectionRunRecord? LastRun, DateTimeOffset? LastSucceededAt);
