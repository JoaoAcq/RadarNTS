using NtRadar.Application.Interfaces;

namespace NtRadar.Infrastructure.Persistence.Repositories;

// Os repositórios do mesmo escopo compartilham o NtRadarDbContext; um SaveChanges grava tudo em uma transação
public sealed class UnitOfWork(NtRadarDbContext context) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        await context.SaveChangesAsync(cancellationToken);
    }
}
