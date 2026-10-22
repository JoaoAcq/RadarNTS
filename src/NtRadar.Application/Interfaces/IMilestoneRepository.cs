using NtRadar.Domain.Entities;

namespace NtRadar.Application.Interfaces;

// Marcos das versões; Add só marca para gravar e alterações em marcos obtidos por GetByIdAsync são gravadas pelo IUnitOfWork
public interface IMilestoneRepository
{
    Task<Milestone?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    // Todos os marcos das versões informadas (qualquer ordem)
    Task<IReadOnlyList<Milestone>> ListByVersionsAsync(IReadOnlyCollection<Guid> noteVersionIds, CancellationToken cancellationToken = default);

    void Add(Milestone milestone);
}
