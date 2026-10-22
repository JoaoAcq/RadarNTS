namespace NtRadar.Application.Features.Collection;

// Resumo de uma execução da coleta, uma linha por fonte (na ordem dos scrapers)
public sealed record CollectionSummary(IReadOnlyList<SourceCollectionResult> Sources)
{
    // Revisões adiadas (análise em andamento): quando > 0, a próxima execução deve ser varredura completa
    public int DeferredRevisions => Sources.Sum(source => source.Deferred);
}
