using NtRadar.Application.Features.Collection;

namespace NtRadar.Application.Tests.Features.Collection;

// Exemplo do contrato: listagem sem itens devolve lista vazia, nunca null
public class INoteSourceScraperTests
{
    // Scraper fake de uma fonte cuja listagem está vazia
    private sealed class EmptyListingScraper : INoteSourceScraper
    {
        public string SourceName => "fake-empty";

        public string CategoryCode => "NFE";

        public Task<IReadOnlyList<CollectedPublication>> CollectAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<CollectedPublication>>([]);
        }

        public Task<ListingCollection> CollectForMaintenanceAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(new ListingCollection([], 0, 0));
        }
    }

    [Fact]
    public async Task CollectAsync_EmptyListing_ReturnsEmptyList()
    {
        INoteSourceScraper scraper = new EmptyListingScraper();

        IReadOnlyList<CollectedPublication> result = await scraper.CollectAsync(CancellationToken.None);

        Assert.NotNull(result);
        Assert.Empty(result);
    }
}
