using NtRadar.Application.Common;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;

namespace NtRadar.Application.Features.PersonalTracking;

// Acompanhamento pessoal (T-501): cria o Tracking no primeiro uso ou troca o estado do existente.
// Erros: DomainException (usuário vazio ou estado inválido); NotFoundException (NT inexistente).
// Corrida: o índice único (UserId, TechnicalNoteId) recusa o segundo INSERT (ConflictException vinda do IUnitOfWork);
// aqui o Tracking é recarregado, agora existente, e o estado é aplicado nele
public sealed class TrackingService(ITrackingRepository trackings, ITechnicalNoteRepository notes, IUnitOfWork unitOfWork)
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
