using NtRadar.Application.Features.Collection;

namespace NtRadar.Application.Tests.Fakes;

// Scraper falso: devolve uma lista fixa, lança uma exceção ou executa o comportamento informado
internal sealed class FakeScraper(
    string sourceName,
    Func<CancellationToken, Task<IReadOnlyList<CollectedPublication>>> collect,
    string categoryCode = "NFE") : INoteSourceScraper
{
    public string SourceName => sourceName;

    public string CategoryCode => categoryCode;

    public int Calls { get; private set; }

    // Itens da listagem que o scraper não conseguiu interpretar (listagem parcial)
    public int Skipped { get; init; }

    public static FakeScraper Returning(string sourceName, params CollectedPublication[] publications)
    {
        return new FakeScraper(sourceName, _ => Task.FromResult<IReadOnlyList<CollectedPublication>>(publications));
    }

    public static FakeScraper Throwing(string sourceName, Exception exception)
    {
        return new FakeScraper(sourceName, _ => Task.FromException<IReadOnlyList<CollectedPublication>>(exception));
    }

    // Nunca termina sozinho: só sai pelo cancelamento (timeout da fonte)
    public static FakeScraper Hanging(string sourceName)
    {
        return new FakeScraper(sourceName, async cancellationToken =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return [];
        });
    }

    public Task<IReadOnlyList<CollectedPublication>> CollectAsync(CancellationToken cancellationToken)
    {
        Calls++;
        return collect(cancellationToken);
    }

    public async Task<ListingCollection> CollectForMaintenanceAsync(CancellationToken cancellationToken)
    {
        Calls++;
        IReadOnlyList<CollectedPublication> publications = await collect(cancellationToken);
        return new ListingCollection(publications, publications.Count + Skipped, Skipped);
    }
}
