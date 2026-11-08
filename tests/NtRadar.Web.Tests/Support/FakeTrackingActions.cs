using NtRadar.Application.Features.PersonalTracking;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Web.Presentation;

namespace NtRadar.Web.Tests.Support;

// ITrackingActions de mentira: guarda as chamadas, pode falhar com uma exceção ou ficar esperando o teste liberar
public sealed class FakeTrackingActions : ITrackingActions
{
    public List<SetTrackingStatusCommand> Commands { get; } = [];

    public List<AddAnnotationCommand> AddedAnnotations { get; } = [];

    public List<DeleteAnnotationCommand> DeletedAnnotations { get; } = [];

    // Instante usado como CreatedAt das anotações criadas
    public DateTimeOffset AnnotationCreatedAt { get; set; } = new(2026, 11, 8, 15, 0, 0, TimeSpan.Zero);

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

    public async Task<AnnotationDto> AddAnnotationAsync(AddAnnotationCommand command, CancellationToken cancellationToken = default)
    {
        if (Gate is not null)
        {
            await Gate;
        }

        if (Failure is not null)
        {
            throw Failure;
        }

        AddedAnnotations.Add(command);
        return new AnnotationDto(Guid.NewGuid(), command.Text.Trim(), AnnotationCreatedAt);
    }

    public async Task DeleteAnnotationAsync(DeleteAnnotationCommand command, CancellationToken cancellationToken = default)
    {
        if (Gate is not null)
        {
            await Gate;
        }

        if (Failure is not null)
        {
            throw Failure;
        }

        DeletedAnnotations.Add(command);
    }
}
