namespace NtRadar.Application.Features.Maintenance;

// Resultado da limpeza de NTs não vigentes (T-206)
public sealed record NonCurrentNotesCleanupSummary(bool DryRun, IReadOnlyList<CategoryCleanupResult> Categories)
{
    public int TotalCandidates => Categories.Sum(category => category.Candidates.Count);

    public int TotalDeleted => Categories.Sum(category => category.Deleted);
}

// Por categoria: CurrentCount = NTs vigentes na listagem do portal; Candidates = números gravados que não são
// vigentes (nem exemplos "EX "); Deleted = NTs apagadas (0 em dry run); Failed = NTs cuja remoção falhou;
// SkippedReason preenchido quando a categoria foi ignorada (scraper falhou ou listagem vazia), sem nenhuma remoção
public sealed record CategoryCleanupResult(
    string CategoryCode,
    string SourceName,
    int CurrentCount,
    IReadOnlyList<string> Candidates,
    int Deleted,
    int Failed,
    string? SkippedReason)
{
    public bool Skipped => SkippedReason is not null;
}
