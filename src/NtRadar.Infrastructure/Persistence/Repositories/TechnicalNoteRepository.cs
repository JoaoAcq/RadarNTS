using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;

namespace NtRadar.Infrastructure.Persistence.Repositories;

public sealed class TechnicalNoteRepository(NtRadarDbContext context) : ITechnicalNoteRepository
{
    public Task<TechnicalNote?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return context.TechnicalNotes.SingleOrDefaultAsync(note => note.Id == id, cancellationToken);
    }

    // No PostgreSQL a coluna é citext e o "==" já não diferencia maiúsculas; o ToUpper nos dois lados mantém
    // a regra também fora dele (provedor InMemory dos testes). Custo: o índice não é usado, mas a consulta
    // já é restrita à categoria e o volume de NTs é pequeno
    public Task<bool> NumberExistsAsync(Guid categoryId, string number, CancellationToken cancellationToken = default)
    {
        string normalized = number.ToUpper();

        return context.TechnicalNotes
            .AnyAsync(note => note.CategoryId == categoryId && note.Number.ToUpper() == normalized, cancellationToken);
    }

    public void Add(TechnicalNote note)
    {
        context.TechnicalNotes.Add(note);
    }
}
