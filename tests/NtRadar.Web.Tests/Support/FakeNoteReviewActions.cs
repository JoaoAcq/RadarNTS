using NtRadar.Application.Features.Analysis;
using NtRadar.Application.Features.TechnicalNotes;
using NtRadar.Web.Presentation;

namespace NtRadar.Web.Tests.Support;

// INoteReviewActions de mentira: guarda as chamadas, pode falhar com uma exceção ou ficar esperando o teste liberar
public sealed class FakeNoteReviewActions : INoteReviewActions
{
    public List<PromoteUnverifiedMilestoneCommand> Promotions { get; } = [];

    public List<CorrectMilestoneCommand> Corrections { get; } = [];

    public List<Guid> Concluded { get; } = [];

    public List<Guid> Requeued { get; } = [];

    // Exceção lançada por qualquer ação (simula conflito, regra de domínio etc.)
    public Exception? Failure { get; set; }

    // Quando definido, a ação só termina depois que o teste completar a tarefa (para ver o estado "enviando")
    public Task? Gate { get; set; }

    public Task PromoteUnverifiedMilestoneAsync(PromoteUnverifiedMilestoneCommand command, CancellationToken cancellationToken = default) =>
        RunAsync(() => Promotions.Add(command));

    public Task CorrectMilestoneAsync(CorrectMilestoneCommand command, CancellationToken cancellationToken = default) =>
        RunAsync(() => Corrections.Add(command));

    public Task ConcludeMilestoneReviewAsync(Guid noteVersionId, CancellationToken cancellationToken = default) =>
        RunAsync(() => Concluded.Add(noteVersionId));

    public Task RequeueFailedAnalysisAsync(Guid noteVersionId, CancellationToken cancellationToken = default) =>
        RunAsync(() => Requeued.Add(noteVersionId));

    private async Task RunAsync(Action record)
    {
        if (Gate is not null)
        {
            await Gate;
        }

        if (Failure is not null)
        {
            throw Failure;
        }

        record();
    }
}
