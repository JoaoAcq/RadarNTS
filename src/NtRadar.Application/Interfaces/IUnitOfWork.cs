namespace NtRadar.Application.Interfaces;

// Grava de uma vez tudo o que os repositórios adicionaram ou alteraram (uma transação por caso de uso).
// SaveChangesAsync lança ConflictException quando o banco recusa por violação de unicidade (ex.: duas abas
// cadastrando a mesma NT); as demais falhas seguem como vieram. Depois de QUALQUER falha as entidades rastreadas
// são desanexadas (o escopo vive o circuito do Blazor Server): a tela deve recarregar os dados antes de seguir.
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
