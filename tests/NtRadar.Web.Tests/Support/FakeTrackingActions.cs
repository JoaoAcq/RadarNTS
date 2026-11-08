using NtRadar.Application.Features.PersonalTracking;
using NtRadar.Web.Presentation;

namespace NtRadar.Web.Tests.Support;

// ITrackingActions de mentira: guarda as chamadas, pode falhar com uma exceção ou ficar esperando o teste liberar
public sealed class FakeTrackingActions : ITrackingActions
{
    public List<SetTrackingStatusCommand> Commands { get; } = [];

    public Exception? Failure { get; set; }

    // Quando definido, a ação só termina depois que o teste completar a tarefa (para ver o estado "salvando")
    public Task? Gate { get; set; }

    public async Task SetStatusAsync(SetTrackingStatusCommand command, CancellationToken cancellationToken = default)
    {
        if (Gate is not null)
        {
            await Gate;
        }

        if (Failure is not null)
        {
            throw Failure;
        }

        Commands.Add(command);
    }
}
