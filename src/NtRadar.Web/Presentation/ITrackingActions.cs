using NtRadar.Application.Features.PersonalTracking;

namespace NtRadar.Web.Presentation;

// Ação de acompanhamento pessoal (T-501) que a ilha TrackingStatusPicker chama. Interface própria da Web para os testes
// de componente (bUnit) trocarem a implementação; a real só delega ao TrackingService num escopo de DI próprio.
// O UserId vai no comando (tirado do estado de autenticação do circuito pela ilha).
// Erros esperados chegam como NotFoundException ou DomainException (mensagens em português)
public interface ITrackingActions
{
    Task SetStatusAsync(SetTrackingStatusCommand command, CancellationToken cancellationToken = default);
}
