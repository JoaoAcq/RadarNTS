namespace NtRadar.Application.Interfaces;

// Grava de uma vez tudo o que os repositórios adicionaram ou alteraram (uma transação por caso de uso)
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
