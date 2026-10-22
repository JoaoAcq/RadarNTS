namespace NtRadar.Application.Features.Collection;

// Resultado da coleta de uma fonte
// Collected: publicações devolvidas pelo scraper (antes de descartar duplicatas e categorias desconhecidas)
// Skipped: publicações de categoria desconhecida; Deferred: revisões adiadas por análise em andamento (o Worker
// força a varredura completa na próxima execução para refazê-las); Failures: publicações que falharam (download, gravação, regra)
// Error: preenchido quando a fonte inteira falhou (scraper com exceção ou timeout); as demais fontes seguem
public sealed record SourceCollectionResult(
    string SourceName,
    int Collected,
    int NewNotes,
    int NewVersions,
    int Revised,
    int HashRecorded,
    int Unchanged,
    int Skipped,
    int Deferred,
    int Failures,
    string? Error)
{
    public bool Succeeded => Error is null;
}
