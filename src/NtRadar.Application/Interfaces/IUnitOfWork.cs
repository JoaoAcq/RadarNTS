namespace NtRadar.Application.Interfaces;

// Grava de uma vez tudo o que os repositórios adicionaram ou alteraram (uma transação por caso de uso).
// SaveChangesAsync lança ConflictException quando o banco recusa por violação de unicidade (Reason Duplicate, ex.: duas
// abas cadastrando a mesma NT) ou porque outra operação alterou a linha depois da leitura (Reason ConcurrentChange,
// T-305: token de concorrência xmin em NoteVersion, Analysis e Milestone); as demais falhas seguem como vieram.
// O token só vale para entidade rastreada: o que for alterado ou removido precisa vir de um método de alteração dos
// repositórios (ex.: IMilestoneRepository.ListByVersionsForUpdateAsync), nunca de uma consulta só de leitura.
// Depois de QUALQUER falha as entidades rastreadas são desanexadas (o escopo vive o circuito do Blazor Server):
// a tela deve recarregar os dados antes de seguir.
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
