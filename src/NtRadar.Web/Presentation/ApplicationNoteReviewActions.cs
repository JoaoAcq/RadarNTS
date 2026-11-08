using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.Analysis;
using NtRadar.Application.Features.TechnicalNotes;
using NtRadar.Application.Interfaces;

namespace NtRadar.Web.Presentation;

// Implementação real: só usuário autenticado revisa (a ilha já esconde os botões, aqui é a garantia de servidor).
// Cada ação roda num escopo próprio de DI: o DbContext do circuito vive a sessão toda e, depois de uma falha
// (ex.: conflito de concorrência), ficaria com entidades desatualizadas; com escopo novo, a próxima tentativa lê do banco.
// Registrada como scoped (por circuito) porque o ICurrentUser vem do estado de autenticação do circuito
public sealed class ApplicationNoteReviewActions(IServiceScopeFactory scopeFactory, ICurrentUser currentUser) : INoteReviewActions
{
    public async Task PromoteUnverifiedMilestoneAsync(PromoteUnverifiedMilestoneCommand command, CancellationToken cancellationToken = default)
    {
        EnsureAuthenticated();
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AnalysisReviewService>()
            .PromoteUnverifiedMilestoneAsync(command, cancellationToken);
    }

    public async Task CorrectMilestoneAsync(CorrectMilestoneCommand command, CancellationToken cancellationToken = default)
    {
        EnsureAuthenticated();
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TechnicalNoteService>()
            .CorrectMilestoneAsync(command, cancellationToken);
    }

    public async Task ConcludeMilestoneReviewAsync(Guid noteVersionId, CancellationToken cancellationToken = default)
    {
        EnsureAuthenticated();
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AnalysisReviewService>()
            .ConcludeMilestoneReviewAsync(noteVersionId, cancellationToken);
    }

    public async Task RequeueFailedAnalysisAsync(Guid noteVersionId, CancellationToken cancellationToken = default)
    {
        EnsureAuthenticated();
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AnalysisReviewService>()
            .RequeueFailedAnalysisAsync(noteVersionId, cancellationToken);
    }

    private void EnsureAuthenticated()
    {
        if (currentUser.UserId is null)
        {
            throw new UnauthorizedAccessException("Entre na sua conta para revisar os marcos.");
        }
    }
}
