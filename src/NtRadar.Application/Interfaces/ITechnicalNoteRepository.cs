using NtRadar.Domain.Entities;

namespace NtRadar.Application.Interfaces;

// Notas Técnicas; Add só marca para gravar (IUnitOfWork.SaveChangesAsync grava)
public interface ITechnicalNoteRepository
{
    Task<TechnicalNote?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    // Número comparado sem diferenciar maiúsculas ("NTC 2026.001" = "ntc 2026.001"), dentro da categoria
    Task<bool> NumberExistsAsync(Guid categoryId, string number, CancellationToken cancellationToken = default);

    void Add(TechnicalNote note);
}
