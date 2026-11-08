using NtRadar.Application.Features.PersonalTracking;
using NtRadar.Application.Features.TechnicalNotes.Queries;

namespace NtRadar.Web.Presentation;

// Ações de acompanhamento pessoal (T-501) e anotações privadas (T-502) que as ilhas chamam. Interface própria da Web para os testes
// de componente (bUnit) trocarem a implementação; a real só delega ao TrackingService num escopo de DI próprio.
// O UserId vai no comando (tirado do estado de autenticação do circuito pela ilha).
// Erros esperados chegam como NotFoundException ou DomainException (mensagens em português)
public interface ITrackingActions
{
    Task SetStatusAsync(SetTrackingStatusCommand command, CancellationToken cancellationToken = default);

    // Devolve a anotação criada (a tela a coloca no topo da lista sem recarregar)
    Task<AnnotationDto> AddAnnotationAsync(AddAnnotationCommand command, CancellationToken cancellationToken = default);

    // Só o dono apaga; a de outro usuário é NotFoundException
    Task DeleteAnnotationAsync(DeleteAnnotationCommand command, CancellationToken cancellationToken = default);
}
