using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Common;
using NtRadar.Application.Interfaces;

namespace NtRadar.Infrastructure.Persistence.Repositories;

// Os repositórios do mesmo escopo compartilham o NtRadarDbContext; um SaveChanges grava tudo em uma transação.
// No Blazor Server o escopo (e o DbContext) vive o circuito inteiro: se a gravação falhar, o ChangeTracker é limpo
// para que a próxima gravação do circuito, sem relação com esta, não tente gravar de novo as entidades recusadas.
// As entidades já carregadas ficam desanexadas; a tela deve recarregar o que for usar depois da falha.
public sealed class UnitOfWork(NtRadarDbContext context) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            context.ChangeTracker.Clear();

            // Token xmin não bateu (T-305): outra operação gravou a linha depois da leitura (ex.: duas promoções do mesmo
            // marco não verificado). Vira ConflictException de alteração concorrente; quem chama recarrega e tenta de novo
            if (exception is DbUpdateConcurrencyException)
            {
                throw new ConflictException(ConflictMessages.ConcurrentChange, exception, ConflictReason.ConcurrentChange);
            }

            // Violação de unicidade (ex.: duas abas cadastrando a mesma NT) vira ConflictException com mensagem amigável;
            // as demais falhas seguem como vieram
            if (UniqueViolationTranslator.TryTranslate(exception, out ConflictException? conflict))
            {
                throw conflict;
            }

            throw;
        }
    }
}
