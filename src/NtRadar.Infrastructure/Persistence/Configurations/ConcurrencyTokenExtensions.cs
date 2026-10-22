using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NtRadar.Infrastructure.Persistence.Configurations;

// Concorrência otimista (T-305) pela coluna de sistema xmin do PostgreSQL: o id da transação que gravou a linha por
// último. Forma recomendada pelo Npgsql (UseXminAsConcurrencyToken saiu): propriedade uint como row version, que o
// provedor mapeia para xid. Propriedade de sombra, para o domínio não conhecer detalhe do banco; o EF lê o xmin junto
// com a entidade, inclui "WHERE xmin = @original" no UPDATE/DELETE e lança DbUpdateConcurrencyException se nenhuma linha
// casar (o UnitOfWork traduz para ConflictException). O nome já é snake_case, então o ApplySnakeCaseNames o mantém.
// O valor original só existe na entidade rastreada: consulta AsNoTracking não traz o xmin, e alterar/remover uma
// entidade assim mandaria "WHERE xmin = 0" (conflito falso). Por isso há métodos de alteração rastreados nos repositórios.
// Coluna de sistema: existe em toda tabela. O dotnet-ef gera AddColumn/DropColumn de xmin ao mapear o token; esses
// comandos são removidos à mão da migration (ver AddXminConcurrencyTokens) e o teste
// MigrationsScript_NeverTouchesTheXminSystemColumn garante que o script nunca cria nem apaga a coluna
internal static class ConcurrencyTokenExtensions
{
    public const string XminPropertyName = "xmin";

    public static EntityTypeBuilder<TEntity> HasXminConcurrencyToken<TEntity>(this EntityTypeBuilder<TEntity> builder)
        where TEntity : class
    {
        builder.Property<uint>(XminPropertyName)
            .HasColumnName(XminPropertyName)
            .HasColumnType("xid")
            .IsRowVersion();

        return builder;
    }
}
