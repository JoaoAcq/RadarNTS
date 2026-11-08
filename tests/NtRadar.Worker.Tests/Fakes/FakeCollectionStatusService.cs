using NtRadar.Application.Features.Collection;

namespace NtRadar.Worker.Tests.Fakes;

internal sealed class FakeCollectionStatusService(CollectionStatusLog log) : ICollectionStatusService
{
    public Task RecordRunAsync(CollectionRunRecord run, CancellationToken cancellationToken = default)
    {
        log.Record(run);
        return log.FailRecording ? Task.FromException(new InvalidOperationException("banco fora do ar")) : Task.CompletedTask;
    }

    public Task<CollectionStatusDto> GetCollectionStatusAsync(CancellationToken cancellationToken = default)
        => throw new NotSupportedException("O Worker só grava a situação da coleta.");
}
