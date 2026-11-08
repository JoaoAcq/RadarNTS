using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Domain.Enums;
using NtRadar.Infrastructure.Persistence;
using NtRadar.Infrastructure.Persistence.Repositories;

namespace NtRadar.Infrastructure.Tests.Persistence.Repositories;

// O InMemory executa LINQ em C# e aceita consultas que o PostgreSQL não traduziria. Aqui a busca é traduzida pelo
// provedor Npgsql (ToQueryString: gera o SQL sem conectar; a connection string não tem credenciais)
public sealed class NoteReadQueryTranslationTests : IDisposable
{
    private readonly NtRadarDbContext _context = new(
        new DbContextOptionsBuilder<NtRadarDbContext>().UseNpgsql("Host=localhost;Database=ntradar_translation_tests").Options);

    public void Dispose()
    {
        _context.Dispose();
    }

    [Theory]
    [InlineData(TechnicalNoteOrder.Recent)]
    [InlineData(TechnicalNoteOrder.Number)]
    public void SearchQuery_WithAllFilters_TranslatesToPostgreSql(TechnicalNoteOrder order)
    {
        NoteReadRepository repository = new(_context);
        NoteSearchCriteria criteria = new(
            "leiaute",
            ["NFE", "CTE"],
            ImpactLevel.High,
            AnalysisStatus.Completed,
            TrackingStatus.NotStarted,
            Guid.NewGuid(),
            order,
            20,
            10);

        string sql = repository.BuildPageQuery(criteria).ToQueryString();

        Assert.Contains("lower(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LIMIT", sql, StringComparison.Ordinal);
        Assert.Contains("OFFSET", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void SearchCountQuery_TranslatesToPostgreSql()
    {
        NoteReadRepository repository = new(_context);
        NoteSearchCriteria criteria = new(null, [], null, null, null, null, TechnicalNoteOrder.Recent, 0, 20);

        string sql = repository.BuildFilteredQuery(criteria).ToQueryString();

        Assert.Contains("FROM technical_note", sql, StringComparison.Ordinal);
    }
}
