using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NtRadar.Application.Common;

namespace NtRadar.Infrastructure.Persistence;

// Traduz a violação de unicidade do PostgreSQL (SqlState 23505) vinda do SaveChanges para a ConflictException da Application.
// Os nomes dos índices seguem o padrão ix_<tabela>_<colunas> do NtRadarDbContext; índice sem mensagem própria usa a genérica.
// Não há entrada para ix_app_user_normalized_email: o Identity grava pelo próprio UserStore (IdentityResult), não pelo UnitOfWork.
internal static class UniqueViolationTranslator
{
    private static readonly IReadOnlyDictionary<string, string> MessagesByConstraint = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["ix_technical_note_category_id_number"] = ConflictMessages.TechnicalNoteNumber,
        ["ix_note_version_technical_note_id_version"] = ConflictMessages.NoteVersion,
        ["ix_category_code"] = ConflictMessages.CategoryCode,
    };

    public static bool TryTranslate(Exception exception, [NotNullWhen(true)] out ConflictException? conflict)
    {
        if (exception is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres })
        {
            string message = postgres.ConstraintName is { } constraint && MessagesByConstraint.TryGetValue(constraint, out string? known)
                ? known
                : ConflictMessages.Generic;

            conflict = new ConflictException(message, exception);
            return true;
        }

        conflict = null;
        return false;
    }
}
