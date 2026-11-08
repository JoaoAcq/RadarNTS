using NtRadar.Application.Features.Analysis;
using NtRadar.Application.Features.TechnicalNotes;

namespace NtRadar.Web.Presentation;

// Ações de revisão do Detalhe (T-304/T-404) que as ilhas interativas chamam. Interface própria da Web para os testes
// de componente (bUnit) trocarem a implementação; a real só delega aos serviços da Application.
// Erros esperados chegam como NotFoundException, DomainException ou ConflictException (mensagens em português)
public interface INoteReviewActions
{
    Task PromoteUnverifiedMilestoneAsync(PromoteUnverifiedMilestoneCommand command, CancellationToken cancellationToken = default);

    Task CorrectMilestoneAsync(CorrectMilestoneCommand command, CancellationToken cancellationToken = default);

    Task ConcludeMilestoneReviewAsync(Guid noteVersionId, CancellationToken cancellationToken = default);

    Task RequeueFailedAnalysisAsync(Guid noteVersionId, CancellationToken cancellationToken = default);
}
