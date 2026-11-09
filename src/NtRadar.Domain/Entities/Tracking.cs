using NtRadar.Domain.Common;
using NtRadar.Domain.Enums;

namespace NtRadar.Domain.Entities;

// Acompanhamento pessoal de uma NT por um usuário (UserId do Identity, T-105)
public sealed class Tracking : Entity
{
    // Construtor para o EF Core (T-103)
    private Tracking()
    {
    }

    private Tracking(Guid userId, Guid technicalNoteId)
    {
        UserId = userId;
        TechnicalNoteId = technicalNoteId;
        Status = TrackingStatus.NotStarted;
    }

    public Guid UserId { get; private set; }

    public Guid TechnicalNoteId { get; private set; }

    public TrackingStatus Status { get; private set; }

    public static Tracking Create(Guid userId, Guid technicalNoteId)
    {
        return new Tracking(
            Guard.NotEmpty(userId, "Usuário"),
            Guard.NotEmpty(technicalNoteId, "NT acompanhada"));
    }

    // Manutenção (T-703): move o acompanhamento para outra NT (junção de NTs duplicadas), mantendo o status
    public void MoveToNote(Guid technicalNoteId)
    {
        TechnicalNoteId = Guard.NotEmpty(technicalNoteId, "NT acompanhada");
    }

    // Qualquer transição entre os 4 estados é permitida (escolha livre do usuário)
    public void ChangeStatus(TrackingStatus status)
    {
        Status = Guard.Defined(status, "Status do acompanhamento");
    }
}
