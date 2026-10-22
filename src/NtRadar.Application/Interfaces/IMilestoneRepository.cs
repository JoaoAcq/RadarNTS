using NtRadar.Domain.Entities;

namespace NtRadar.Application.Interfaces;

// Marcos das versões; Add só marca para gravar e alterações em marcos obtidos por GetByIdAsync ou
// ListByVersionsForUpdateAsync são gravadas pelo IUnitOfWork.
// T-305: Milestone tem token de concorrência (xmin) guardado só pelo rastreamento; marco que vai ser alterado ou
// removido precisa vir de um método de alteração (GetByIdAsync, ListByVersionsForUpdateAsync), nunca de ListByVersionsAsync
public interface IMilestoneRepository
{
    // Rastreado (caminho de alteração: correção manual)
    Task<Milestone?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    // Só leitura (Cronograma): todos os marcos das versões informadas (qualquer ordem), sem rastreamento.
    // Não altere nem remova o que vier daqui
    Task<IReadOnlyList<Milestone>> ListByVersionsAsync(IReadOnlyCollection<Guid> noteVersionIds, CancellationToken cancellationToken = default);

    // Caminho de alteração (T-305): os mesmos marcos, rastreados com o token de concorrência lido, para Remove/alterações
    Task<IReadOnlyList<Milestone>> ListByVersionsForUpdateAsync(IReadOnlyCollection<Guid> noteVersionIds, CancellationToken cancellationToken = default);

    void Add(Milestone milestone);

    // Marca para apagar um marco carregado por GetByIdAsync ou ListByVersionsForUpdateAsync (rastreado); marco sem
    // rastreamento é recusado com InvalidOperationException (sem o token, o banco acusaria alteração concorrente falsa).
    // Uso restrito à análise (T-303): marcos da IA não corrigidos da própria versão reanalisada, substituídos pelos novos
    // (o conteúdo da análise anterior continua gravado em JSONB, com os marcos dela)
    void Remove(Milestone milestone);
}
