using NtRadar.Domain.Entities;

namespace NtRadar.Application.Interfaces;

// Acompanhamento pessoal das NTs (T-501); Add só marca para gravar (IUnitOfWork.SaveChangesAsync grava)
public interface ITrackingRepository
{
    // Rastreado (caminho de alteração: Tracking.ChangeStatus grava pelo IUnitOfWork); null quando o usuário ainda não
    // acompanha a NT
    Task<Tracking?> GetAsync(Guid userId, Guid technicalNoteId, CancellationToken cancellationToken = default);

    void Add(Tracking tracking);
}
