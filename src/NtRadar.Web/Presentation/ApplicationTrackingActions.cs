using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.PersonalTracking;
using NtRadar.Application.Features.TechnicalNotes.Queries;

namespace NtRadar.Web.Presentation;

// Implementação real: cada ação roda num escopo próprio de DI (o DbContext do circuito vive a sessão toda e, depois de uma
// falha, ficaria com entidades desatualizadas). O ICurrentUser do escopo não é confiável aqui (sem AuthenticationStateProvider
// inicializado), por isso o UserId vem explícito no comando; usuário vazio é recusado pelo TrackingService
public sealed class ApplicationTrackingActions(IServiceScopeFactory scopeFactory) : ITrackingActions
{
    public async Task SetStatusAsync(SetTrackingStatusCommand command, CancellationToken cancellationToken = default)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TrackingService>().SetStatusAsync(command, cancellationToken);
    }

    public async Task<AnnotationDto> AddAnnotationAsync(AddAnnotationCommand command, CancellationToken cancellationToken = default)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<TrackingService>().AddAnnotationAsync(command, cancellationToken);
    }

    public async Task DeleteAnnotationAsync(DeleteAnnotationCommand command, CancellationToken cancellationToken = default)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TrackingService>().DeleteAnnotationAsync(command, cancellationToken);
    }
}
