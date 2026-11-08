using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.Collection;
using NtRadar.Web.Presentation;

namespace NtRadar.Web.Tests.Presentation;

// Ligação do indicador da barra superior com a consulta de status da coleta da Application (T-407)
public class ApplicationCollectionStatusSourceTests
{
    private static readonly DateTimeOffset Finished = new(2026, 10, 22, 18, 0, 0, TimeSpan.Zero);

    private static CollectionRunRecord Run(CollectionRunOutcome outcome) =>
        new(Guid.NewGuid(), Finished.AddMinutes(-2), Finished, outcome, false, 1, 0, 0, 0, 0, 0);

    private static Task<CollectionStatusView> GetAsync(CollectionStatusDto dto) =>
        new ApplicationCollectionStatusSource(new ServiceCollection().AddSingleton<ICollectionStatusService>(new StubStatusService(dto)).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>()).GetAsync();

    [Fact]
    public async Task NeverRan_IsUnknown()
    {
        CollectionStatusView view = await GetAsync(new CollectionStatusDto(null, null));

        Assert.Equal(CollectionStatusView.Unknown, view);
    }

    [Fact]
    public async Task SucceededRun_MapsFinishTimeAndSuccess()
    {
        CollectionStatusView view = await GetAsync(new CollectionStatusDto(Run(CollectionRunOutcome.Succeeded), Finished));

        Assert.Equal(new CollectionStatusView(Finished, true, false), view);
    }

    [Fact]
    public async Task FailedRun_MapsToFailure()
    {
        CollectionStatusView view = await GetAsync(new CollectionStatusDto(Run(CollectionRunOutcome.Failed), Finished.AddHours(-6)));

        Assert.Equal(new CollectionStatusView(Finished, false, false), view);
    }

    // Parte das fontes coletou: a coleta segue funcionando, então não é mostrada como falha total
    [Fact]
    public async Task PartiallySucceededRun_IsNotShownAsFailed()
    {
        CollectionStatusView view = await GetAsync(new CollectionStatusDto(Run(CollectionRunOutcome.PartiallySucceeded), Finished));

        Assert.True(view.Succeeded);
    }

    // Serviço que não consegue ser criado (ex.: sem connection string) falha em GetAsync, onde o componente captura
    [Fact]
    public async Task ServiceThatCannotBeCreated_FailsInsideGetAsync_NotInTheConstructor()
    {
        ServiceCollection services = new();
        services.AddScoped<ICollectionStatusService>(_ => throw new InvalidOperationException("sem connection string"));
        await using ServiceProvider provider = services.BuildServiceProvider();

        ApplicationCollectionStatusSource source = new(provider.GetRequiredService<IServiceScopeFactory>());

        await Assert.ThrowsAsync<InvalidOperationException>(() => source.GetAsync());
    }

    // T-608: o chip e a página rodam ao mesmo tempo; com o DbContext da requisição compartilhado a consulta do chip
    // falhava e virava "Coleta sem registro". A fonte precisa usar um escopo próprio, nunca o da requisição.
    [Fact]
    public async Task UsesItsOwnScope_EvenWhileTheRequestScopeIsBusy()
    {
        ServiceCollection services = new();
        services.AddScoped<BusyContext>();
        services.AddScoped<ICollectionStatusService, BusyContextStatusService>();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope requestScope = provider.CreateAsyncScope();
        requestScope.ServiceProvider.GetRequiredService<BusyContext>().Busy = true; // consulta da página em andamento

        ApplicationCollectionStatusSource source = new(provider.GetRequiredService<IServiceScopeFactory>());
        CollectionStatusView view = await source.GetAsync();

        Assert.Equal(new CollectionStatusView(Finished, true, false), view);
    }

    private sealed class BusyContext
    {
        public bool Busy { get; set; }
    }

    private sealed class BusyContextStatusService(BusyContext context) : ICollectionStatusService
    {
        public Task RecordRunAsync(CollectionRunRecord run, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<CollectionStatusDto> GetCollectionStatusAsync(CancellationToken cancellationToken = default) =>
            context.Busy
                ? throw new InvalidOperationException("A second operation was started on this context")
                : Task.FromResult(new CollectionStatusDto(Run(CollectionRunOutcome.Succeeded), Finished));
    }

    private sealed class StubStatusService(CollectionStatusDto dto) : ICollectionStatusService
    {
        public Task RecordRunAsync(CollectionRunRecord run, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<CollectionStatusDto> GetCollectionStatusAsync(CancellationToken cancellationToken = default) => Task.FromResult(dto);
    }
}
