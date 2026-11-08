using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.Collection;

namespace NtRadar.Web.Presentation;

// Indicador da barra superior ligado à consulta de status da coleta da Application (T-407).
// Sem execução registrada = desconhecido. Falhou só quando a execução inteira falhou (Failed); sucesso parcial
// (parte das fontes) conta como coletado. O DTO não informa "coletando agora", então IsRunning fica sempre false
// O serviço é resolvido só dentro de GetAsync: sem banco configurado a criação do DbContext lança, e esse erro precisa
// cair no try/catch do componente (resolvido no construtor, derrubaria o layout de todas as páginas)
public sealed class ApplicationCollectionStatusSource(IServiceProvider services) : ICollectionStatusSource
{
    public async Task<CollectionStatusView> GetAsync(CancellationToken cancellationToken = default)
    {
        ICollectionStatusService statusService = services.GetRequiredService<ICollectionStatusService>();
        CollectionStatusDto status = await statusService.GetCollectionStatusAsync(cancellationToken);

        return status.LastRun is { } lastRun
            ? new CollectionStatusView(lastRun.FinishedAt, lastRun.Outcome != CollectionRunOutcome.Failed, false)
            : CollectionStatusView.Unknown;
    }
}
