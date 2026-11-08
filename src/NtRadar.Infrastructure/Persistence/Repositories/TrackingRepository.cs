using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;

namespace NtRadar.Infrastructure.Persistence.Repositories;

// Acompanhamento pessoal (T-501): carga rastreada para a troca de estado ser gravada pelo SaveChanges da unidade de trabalho.
// O índice único (UserId, TechnicalNoteId) garante um acompanhamento por usuário e NT
public sealed class TrackingRepository(NtRadarDbContext context) : ITrackingRepository
{
    public Task<Tracking?> GetAsync(Guid userId, Guid technicalNoteId, CancellationToken cancellationToken = default)
    {
        return context.Trackings.SingleOrDefaultAsync(
            tracking => tracking.UserId == userId && tracking.TechnicalNoteId == technicalNoteId,
            cancellationToken);
    }

    public void Add(Tracking tracking)
    {
        context.Trackings.Add(tracking);
    }
}
