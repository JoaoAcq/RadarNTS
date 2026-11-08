using NtRadar.Application.Common;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Common;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Domain.Entities;

namespace NtRadar.Application.Features.PersonalTracking;

// Acompanhamento pessoal (T-501) e anotações privadas (T-502): cria o Tracking no primeiro uso ou troca o estado do existente.
// Erros: DomainException (usuário vazio ou estado inválido); NotFoundException (NT inexistente).
// Corrida: o índice único (UserId, TechnicalNoteId) recusa o segundo INSERT (ConflictException vinda do IUnitOfWork);
// aqui o Tracking é recarregado, agora existente, e o estado é aplicado nele
public sealed class TrackingService(ITrackingRepository trackings, ITechnicalNoteRepository notes, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public async Task SetStatusAsync(SetTrackingStatusCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.UserId == Guid.Empty)
        {
            throw new DomainException("Usuário é obrigatório.");
        }

        if (await notes.GetByIdAsync(command.TechnicalNoteId, cancellationToken) is null)
        {
            throw new NotFoundException("Nota técnica não encontrada.");
        }

        try
        {
            await ApplyAsync(command, cancellationToken);
        }
        catch (ConflictException exception) when (exception.Reason == ConflictReason.Duplicate)
        {
            // Outra sessão criou o acompanhamento entre a leitura e a gravação: uma única nova tentativa sobre o existente
            await ApplyAsync(command, cancellationToken);
        }
    }

    // Anotação privada (T-502): cria o Tracking (NotStarted) se o usuário ainda não acompanha a NT e grava a anotação nele.
    // Devolve a anotação criada para a tela atualizar a lista sem recarregar. Mesma corrida do SetStatusAsync (uma nova tentativa)
    public async Task<AnnotationDto> AddAnnotationAsync(AddAnnotationCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.UserId == Guid.Empty)
        {
            throw new DomainException("Usuário é obrigatório.");
        }

        if (await notes.GetByIdAsync(command.TechnicalNoteId, cancellationToken) is null)
        {
            throw new NotFoundException("Nota técnica não encontrada.");
        }

        try
        {
            return await AddAsync(command, cancellationToken);
        }
        catch (ConflictException exception) when (exception.Reason == ConflictReason.Duplicate)
        {
            return await AddAsync(command, cancellationToken);
        }
    }

    // Só o dono apaga: a busca já filtra pelo UserId, então a anotação de outro usuário é "não encontrada" (não revela que existe)
    public async Task DeleteAnnotationAsync(DeleteAnnotationCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.UserId == Guid.Empty)
        {
            throw new DomainException("Usuário é obrigatório.");
        }

        Annotation annotation = await trackings.GetAnnotationAsync(command.UserId, command.AnnotationId, cancellationToken)
            ?? throw new NotFoundException("Anotação não encontrada.");

        trackings.RemoveAnnotation(annotation);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task<AnnotationDto> AddAsync(AddAnnotationCommand command, CancellationToken cancellationToken)
    {
        Tracking? tracking = await trackings.GetAsync(command.UserId, command.TechnicalNoteId, cancellationToken);
        bool isNew = tracking is null;
        tracking ??= Tracking.Create(command.UserId, command.TechnicalNoteId);

        // Valida o texto antes de marcar qualquer coisa para gravar
        Annotation annotation = Annotation.Create(tracking.Id, command.Text, timeProvider.GetUtcNow());

        if (isNew)
        {
            trackings.Add(tracking);
        }

        trackings.AddAnnotation(annotation);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new AnnotationDto(annotation.Id, annotation.Text, annotation.CreatedAt);
    }

    private async Task ApplyAsync(SetTrackingStatusCommand command, CancellationToken cancellationToken)
    {
        Tracking? tracking = await trackings.GetAsync(command.UserId, command.TechnicalNoteId, cancellationToken);

        if (tracking is null)
        {
            tracking = Tracking.Create(command.UserId, command.TechnicalNoteId);
            tracking.ChangeStatus(command.Status);
            trackings.Add(tracking);
        }
        else
        {
            tracking.ChangeStatus(command.Status);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
