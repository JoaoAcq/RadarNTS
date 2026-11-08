using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.Collection;

namespace NtRadar.Web.Presentation;

// Indicador da barra superior ligado à consulta de status da coleta da Application (T-407).
// Sem execução registrada = desconhecido. Falhou só quando a execução inteira falhou (Failed); sucesso parcial
// (parte das fontes) conta como coletado. O DTO não informa "coletando agora", então IsRunning fica sempre false
// O serviço é resolvido só dentro de GetAsync: sem banco configurado a criação do DbContext lança, e esse erro precisa
// cair no try/catch do componente (resolvido no construtor, derrubaria o layout de todas as páginas).
// Escopo PRÓPRIO por consulta (T-608): o chip é inicializado ao mesmo tempo que a página, e no SSR ambos dividiam o
// DbContext da requisição; a consulta concorrente lançava "second operation was started", o componente engolia o erro
// e mostrava "Coleta sem registro" só nas páginas que consultam o banco.
public sealed class ApplicationCollectionStatusSource(IServiceScopeFactory scopeFactory) : ICollectionStatusSource
{
    public async Task<CollectionStatusView> GetAsync(CancellationToken cancellationToken = default)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        ICollectionStatusService statusService = scope.ServiceProvider.GetRequiredService<ICollectionStatusService>();
        CollectionStatusDto status = await statusService.GetCollectionStatusAsync(cancellationToken);

        return status.LastRun is { } lastRun
            ? new CollectionStatusView(lastRun.FinishedAt, lastRun.Outcome != CollectionRunOutcome.Failed, false)
            : CollectionStatusView.Unknown;
    }
}
