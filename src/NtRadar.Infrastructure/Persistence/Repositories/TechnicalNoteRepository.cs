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
    // já é restrita à categoria e o volume de NTs é pequeno. O valor do cliente usa ToUpperInvariant (T-106) para não
    // depender da cultura do servidor (em tr-TR "i".ToUpper() vira "İ"); o lado do banco vira upper() no SQL
    public Task<bool> NumberExistsAsync(Guid categoryId, string number, CancellationToken cancellationToken = default)
    {
        string normalized = number.ToUpperInvariant();

        return context.TechnicalNotes
            .AnyAsync(note => note.CategoryId == categoryId && note.Number.ToUpper() == normalized, cancellationToken);
    }

    public void Add(TechnicalNote note)
    {
        context.TechnicalNotes.Add(note);
    }
}
