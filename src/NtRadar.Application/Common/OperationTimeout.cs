namespace NtRadar.Application.Common;

// Timeout próprio de uma operação externa (scraper, download do PDF), ligado ao token do chamador.
// O estouro do timeout vira TimeoutException (falha isolada do item), enquanto o cancelamento do chamador segue
// como cancelamento. Compartilhado pela coleta (T-205) e pela análise (T-303)
internal static class OperationTimeout
{
    public static async Task<T> RunAsync<T>(
        Func<CancellationToken, Task<T>> action,
        TimeSpan timeout,
        string timeoutMessage,
        CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        try
        {
            return await action(timeoutSource.Token);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested && timeoutSource.IsCancellationRequested)
        {
            throw new TimeoutException(timeoutMessage, exception);
        }
    }

    // Cancelamento pedido pelo chamador (host parando): o único erro que os casos de uso propagam
    public static bool IsCallerCancellation(Exception exception, CancellationToken cancellationToken)
    {
        return exception is OperationCanceledException && cancellationToken.IsCancellationRequested;
    }
}
