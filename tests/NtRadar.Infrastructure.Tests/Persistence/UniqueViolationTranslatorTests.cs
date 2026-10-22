using Microsoft.EntityFrameworkCore;
using Npgsql;
using NtRadar.Application.Common;
using NtRadar.Infrastructure.Persistence;

namespace NtRadar.Infrastructure.Tests.Persistence;

// Tradução da violação de unicidade do PostgreSQL (SqlState 23505) para a ConflictException da Application (T-106)
public sealed class UniqueViolationTranslatorTests
{
    internal static DbUpdateException UniqueViolation(string? constraintName)
    {
        PostgresException postgres = new(
            messageText: "duplicate key value violates unique constraint",
            severity: "ERROR",
            invariantSeverity: "ERROR",
            sqlState: PostgresErrorCodes.UniqueViolation,
            constraintName: constraintName);

        return new DbUpdateException("An error occurred while saving the entity changes.", postgres);
    }

    [Theory]
    [InlineData("ix_technical_note_category_id_number", "Já existe uma NT com este número nesta categoria.")]
    [InlineData("ix_note_version_technical_note_id_version", "Esta versão já está cadastrada para a NT.")]
    [InlineData("ix_category_code", "Já existe uma categoria com este código.")]
    public void TryTranslate_KnownUniqueIndex_ReturnsFriendlyMessage(string constraintName, string expectedMessage)
    {
        DbUpdateException exception = UniqueViolation(constraintName);

        Assert.True(UniqueViolationTranslator.TryTranslate(exception, out ConflictException? conflict));
        Assert.Equal(expectedMessage, conflict!.Message);
        Assert.Same(exception, conflict.InnerException);
    }

    [Theory]
    [InlineData("ix_tracking_user_id_technical_note_id")]
    // O Identity grava pelo próprio UserStore, não pelo UnitOfWork: sem mensagem própria aqui
    [InlineData("ix_app_user_normalized_email")]
    [InlineData(null)]
    public void TryTranslate_UnknownOrMissingConstraint_ReturnsGenericMessage(string? constraintName)
    {
        Assert.True(UniqueViolationTranslator.TryTranslate(UniqueViolation(constraintName), out ConflictException? conflict));
        Assert.Equal("Já existe um registro com estes dados.", conflict!.Message);
    }

    [Fact]
    public void TryTranslate_OtherPostgresError_IsNotTranslated()
    {
        PostgresException foreignKey = new("insert or update violates foreign key constraint", "ERROR", "ERROR", PostgresErrorCodes.ForeignKeyViolation);

        Assert.False(UniqueViolationTranslator.TryTranslate(new DbUpdateException("fk", foreignKey), out ConflictException? conflict));
        Assert.Null(conflict);
    }

    [Fact]
    public void TryTranslate_DbUpdateExceptionWithoutPostgresInner_IsNotTranslated()
    {
        Assert.False(UniqueViolationTranslator.TryTranslate(new DbUpdateException("generic"), out ConflictException? conflict));
        Assert.Null(conflict);
    }

    [Fact]
    public void TryTranslate_NonDbUpdateException_IsNotTranslated()
    {
        PostgresException unique = new("duplicate", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation);

        // Só a falha do SaveChanges (DbUpdateException) é traduzida
        Assert.False(UniqueViolationTranslator.TryTranslate(new InvalidOperationException("x", unique), out _));
    }
}
