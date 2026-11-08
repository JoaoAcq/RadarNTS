using NtRadar.Application.Features.Collection;

namespace NtRadar.Worker.Tests.Fakes;

// Registro compartilhado das execuções gravadas pelo Worker (T-407); FailRecording simula o banco fora do ar
internal sealed class CollectionStatusLog
{
    private readonly SemaphoreSlim _records = new(0);

    public List<CollectionRunRecord> Runs { get; } = [];

    public bool FailRecording { get; set; }

    public int Attempts { get; private set; }

    public void Record(CollectionRunRecord run)
    {
        lock (Runs)
        {
            Attempts++;
            if (!FailRecording)
            {
                Runs.Add(run);
            }
        }

        _records.Release();
    }

    // Espera (em tempo real) a próxima tentativa de gravação
    public Task<bool> WaitForRecordAsync(TimeSpan timeout) => _records.WaitAsync(timeout);
}
